using System;
using System.Threading.Tasks;
using Fantasy;
using Fantasy.Network;
using UnityEngine;

namespace FPSGame.Client
{
    // 管理客户端的 KCP 连接、开发期登录、快照接收与断线通知
    public sealed class FantasyConnection : IDisposable
    {
        // 开发期账号密码，T13 接入真实账号后替换
        private const string DevAccount = "dev";
        private const string DevPassword = "dev";

        // 当前连接，登录成功后可用
        public Session Session { get; private set; }

        // 服务端分配的玩家编号
        public long PlayerId { get; private set; }

        // 服务端分配的英雄编号，用于查找本地角色外观
        public uint HeroId { get; private set; }

        // 最近连接收到的快照历史，登录成功后创建，断线或释放时清空
        public SnapshotBuffer Snapshots { get; private set; }

        // 收到并写入缓冲的新快照通知，参数为独立副本而不是池化消息
        public event Action<SnapshotFrame> SnapshotReceived;

        // 断线通知，参数为断开原因
        public event Action<SessionDisconnectReason> Disconnected;

        // 使用开发期账号连接本地服
        public Task ConnectAsync(string host, int port)
        {
            return ConnectAsync(host, port, DevAccount, DevPassword);
        }

        // 连接服务器并发送登录请求
        public async Task ConnectAsync(string host, int port, string account, string password)
        {
            Dispose();

            // 使用完整类型名，避免与当前 Session 属性同名
            var session = await Fantasy.Session.Connect($"{host}:{port}", NetworkProtocolType.KCP);
            Session = session;
            session.Disconnected += HandleDisconnected;

            // 响应对象来自对象池，用完立即归还
            using var response = await session.C2G_LoginRequest(account, password);
            if (response.ErrorCode != 0)
            {
                Debug.LogError($"[Login] failed error={response.ErrorCode}");
                Dispose();
                return;
            }

            PlayerId = response.PlayerId;
            HeroId = response.HeroId;
            Debug.Log($"[Login] success playerId={PlayerId} heroId={HeroId}");

            // 登录成功后开始接收服务端推送的快照
            Snapshots = new SnapshotBuffer();
            session.On<G2C_Snapshot>(HandleSnapshot);
        }

        // 在回调内把池化快照复制进缓冲，并通知外部本次新帧
        private void HandleSnapshot(Session session, G2C_Snapshot message)
        {
            if (Session != session || Snapshots == null)
            {
                return;
            }

            // Add 内部立即复制所有字段，回调结束后消息会被对象池回收
            if (Snapshots.Add(message, Time.timeAsDouble))
            {
                SnapshotReceived?.Invoke(Snapshots.Latest);
            }
        }

        // 记录断线原因、清空失效连接与快照并通知外部
        private void HandleDisconnected(Session session, SessionDisconnectReason reason)
        {
            Debug.LogWarning($"[Fantasy] Disconnected: {reason}");

            if (Session == session)
            {
                // Session 释放时会自动清空监听，这里只清理本地引用
                Session = null;
                PlayerId = 0;
                HeroId = 0;
                if (Snapshots != null)
                {
                    Snapshots.Clear();
                }
            }

            Disconnected?.Invoke(reason);
        }

        // 关闭当前连接、退订快照监听并清空状态
        public void Dispose()
        {
            if (Session == null)
            {
                return;
            }

            // 先退订再释放，避免释放过程中收到残留回调
            if (Snapshots != null)
            {
                Session.Off<G2C_Snapshot>(HandleSnapshot);
                Snapshots.Clear();
            }

            Session.Disconnected -= HandleDisconnected;
            Session.Dispose();
            Session = null;
            PlayerId = 0;
            HeroId = 0;
        }
    }
}
