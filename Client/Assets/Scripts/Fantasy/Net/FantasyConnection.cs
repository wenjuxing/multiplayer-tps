using System;
using System.Threading.Tasks;
using Fantasy;
using Fantasy.Network;
using FPSGame.Shared.Auth;
using UnityEngine;

namespace FPSGame.Client
{
    // 管理客户端的 KCP 连接、账号登录、快照接收与断线通知
    public sealed class FantasyConnection : IDisposable
    {
        // 当前连接，登录成功后可用
        public Session Session { get; private set; }

        // 服务端分配的玩家编号
        public long PlayerId { get; private set; }

        // 服务端分配的英雄编号，用于查找本地角色外观
        public uint HeroId { get; private set; }

        // 登录成功后的规范化账号，断线或释放时清空
        public string Account { get; private set; } = string.Empty;

        // 最近一次登录失败的客户端提示文案
        public string LastLoginError { get; private set; } = string.Empty;

        // 最近连接收到的快照历史，登录成功后创建，断线或释放时清空
        public SnapshotBuffer Snapshots { get; private set; }

        // 收到并写入缓冲的新快照通知，参数为独立副本而不是池化消息
        public event Action<SnapshotFrame> SnapshotReceived;

        // 收到敌人受击、死亡与攻击事件的通知，参数为敌人编号与事件类型
        public event Action<long, uint> EnemyEventReceived;

        // 断线通知，参数为断开原因
        public event Action<SessionDisconnectReason> Disconnected;

        // 连接服务器并使用调用方传入的账号密码登录，返回是否登录成功
        public async Task<bool> ConnectAsync(string host, int port, string account, string password)
        {
            Dispose();
            LastLoginError = string.Empty;

            // 使用完整类型名，避免与当前 Session 属性同名
            var session = await Fantasy.Session.Connect($"{host}:{port}", NetworkProtocolType.KCP);
            Session = session;
            session.Disconnected += HandleDisconnected;

            // 响应对象来自对象池，用完立即归还
            using var response = await session.C2G_LoginRequest(account, password);
            if (response.ErrorCode != 0)
            {
                // 登录失败时保存中文文案并关闭本次连接，不保留任何登录状态
                LastLoginError = MapLoginError(response.ErrorCode);
                Debug.LogError($"[Login] failed error={response.ErrorCode} message={LastLoginError}");
                Dispose();
                return false;
            }

            // 保存服务端返回的编号与规范化账号，日志不记录密码
            PlayerId = response.PlayerId;
            HeroId = response.HeroId;
            Account = AccountRules.NormalizeUsername(account);
            Debug.Log($"[Login] success playerId={PlayerId} heroId={HeroId} account={Account}");

            // 登录成功后开始接收服务端推送的快照与敌人事件
            Snapshots = new SnapshotBuffer();
            session.On<G2C_Snapshot>(HandleSnapshot);
            session.On<G2C_EnemyEvent>(HandleEnemyEvent);
            return true;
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

        // 把敌人事件转发给表现层，忽略旧连接残留的回调
        private void HandleEnemyEvent(Session session, G2C_EnemyEvent message)
        {
            if (Session != session)
            {
                return;
            }

            EnemyEventReceived?.Invoke(message.EnemyId, message.EventType);
        }

        // 记录断线原因、清空失效连接与快照并通知外部；只处理当前连接的断线，旧会话的迟到通知直接忽略
        private void HandleDisconnected(Session session, SessionDisconnectReason reason)
        {
            if (Session != session)
            {
                return;
            }

            Debug.LogWarning($"[Fantasy] Disconnected: {reason}");

            // Session 释放时会自动清空监听，这里只清理本地引用
            Session = null;
            ClearLoginState();
            if (Snapshots != null)
            {
                Snapshots.Clear();
            }

            Disconnected?.Invoke(reason);
        }

        // 关闭当前连接、退订快照监听并清空状态，未连接时也可重复调用
        public void Dispose()
        {
            // 仅在存在连接时退订并释放，避免释放过程中收到残留回调
            if (Session != null)
            {
                if (Snapshots != null)
                {
                    Session.Off<G2C_Snapshot>(HandleSnapshot);
                }

                Session.Off<G2C_EnemyEvent>(HandleEnemyEvent);
                Session.Disconnected -= HandleDisconnected;
                Session.Dispose();
                Session = null;
            }

            // 无论是否持有连接都清空快照与登录状态，保证断线后可复用同一实例重连
            if (Snapshots != null)
            {
                Snapshots.Clear();
            }

            ClearLoginState();
        }

        // 清空玩家编号、英雄编号与账号等登录状态
        private void ClearLoginState()
        {
            PlayerId = 0;
            HeroId = 0;
            Account = string.Empty;
        }

        // 把服务端错误码映射为客户端提示文案，数值沿用旧账号结果码
        private static string MapLoginError(uint errorCode)
        {
            switch (errorCode)
            {
                case 1:
                    return "用户名或密码格式不正确";
                case 2:
                    return "用户名或密码错误";
                case 3:
                    return "尝试过多，请稍后再试";
                case 5:
                    return "服务暂不可用";
                default:
                    return "登录失败";
            }
        }
    }
}
