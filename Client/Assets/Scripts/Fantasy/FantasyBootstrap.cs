using UnityEngine;

namespace FPSGame.Client
{
    // 启动 Fantasy 客户端，后续任务在这里接入连接与登录
    public sealed class FantasyBootstrap : MonoBehaviour
    {
        // 创建 [Fantasy] 宿主对象，驱动网络回调和计时器
        private void Start()
        {
            // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
            Fantasy.Client.Start();
            Debug.Log("[Fantasy] Client started");
        }
    }
}
