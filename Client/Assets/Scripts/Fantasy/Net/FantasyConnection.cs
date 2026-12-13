using System;
using System.Threading.Tasks;
using Fantasy;
using Fantasy.Network;
using UnityEngine;

namespace FPSGame.Client
{
    // 管理客户端的 KCP 连接、开发期登录与断线通知
    public sealed class FantasyConnection : IDisposable
    {
        // 开发期账号密码，T13 接入真实账号后替换
        private const string DevAccount = "dev";
        private const string DevPassword = "dev";

        // 当前连接，登录成功后可用
        public Session Session { get; private set; }

        // 服务端分配的玩家编号
        public long PlayerId { get; private set; }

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
            Debug.Log($"[Login] success playerId={PlayerId}");
        }

        // 记录断线原因、清空失效连接并通知外部
        private void HandleDisconnected(Session session, SessionDisconnectReason reason)
        {
            Debug.LogWarning($"[Fantasy] Disconnected: {reason}");

            if (Session == session)
            {
                Session = null;
                PlayerId = 0;
            }

            Disconnected?.Invoke(reason);
        }

        // 关闭当前连接并清空状态
        public void Dispose()
        {
            if (Session == null)
            {
                return;
            }

            Session.Disconnected -= HandleDisconnected;
            Session.Dispose();
            Session = null;
            PlayerId = 0;
        }
    }
}
