using System;
using UnityEngine;

namespace FPSGame.Client
{
    // 启动 Fantasy 客户端并连接本地开发服
    public sealed class FantasyBootstrap : MonoBehaviour
    {
        // 当前客户端连接，停止 Play 时关闭
        private FantasyConnection connection;

        // 创建 [Fantasy] 宿主对象并尝试登录本地服
        private async void Start()
        {
            try
            {
                // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
                Fantasy.Client.Start();
                Debug.Log("[Fantasy] Client started");

                connection = new FantasyConnection();
                await connection.ConnectAsync("127.0.0.1", 20000);
            }
            catch (Exception e)
            {
                // 连接超时或服务器未启动时打印原因，不留下未处理异常
                Debug.LogError($"[Fantasy] Connect failed: {e}");
                connection?.Dispose();
                connection = null;
            }
        }

        // 停止 Play 或销毁对象时关闭连接
        private void OnDestroy()
        {
            connection?.Dispose();
            connection = null;
        }
    }
}
