using UnityEngine;

namespace FPSGame.Client
{
    // 保存客户端默认连接的服务器地址与 KCP 端口。
    [CreateAssetMenu(fileName = "ClientNetworkConfig", menuName = "FPSGame/Client Network Config")]
    public sealed class ClientNetworkConfig : ScriptableObject
    {
        // 默认本地服务器地址。
        public const string DefaultHost = "127.0.0.1";

        // 默认 KCP 服务端端口。
        public const int DefaultPort = 20000;

        // Resources 目录中的配置资产名。
        public const string ResourceName = "ClientNetworkConfig";

        // Inspector 中配置的默认服务器地址。
        [SerializeField] private string host = DefaultHost;

        // Inspector 中配置的默认 KCP 端口。
        [SerializeField] private int port = DefaultPort;

        // 返回去除首尾空白后的服务器地址，空白时使用默认地址。
        public string Host => string.IsNullOrWhiteSpace(host) ? DefaultHost : host.Trim();

        // 返回合法范围内的端口，超出范围时使用默认端口。
        public int Port => port >= 1 && port <= 65535 ? port : DefaultPort;
    }
}
