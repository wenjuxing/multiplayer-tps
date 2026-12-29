using System;
using System.Globalization;
using UnityEngine;

namespace FPSGame.Client
{
    // 保存客户端一次运行内复用的服务器地址与端口。
    internal readonly struct ServerEndpoint
    {
        // 保存解析后的服务器地址和 KCP 端口。
        public ServerEndpoint(string host, int port)
        {
            Host = host;
            Port = port;
        }

        // 当前服务器主机名或 IP。
        public string Host { get; }

        // 当前 KCP 端口。
        public int Port { get; }

        // 输出便于日志排查的 host:port。
        public override string ToString()
        {
            return $"{Host}:{Port}";
        }
    }

    // 按命令行覆盖优先规则解析客户端服务器地址。
    internal static class ServerEndpointResolver
    {
        // Windows 客户端和编辑器识别的服务器参数名。
        private const string ArgumentName = "-server";

        // 读取配置资产与命令行参数并返回本次运行使用的地址。
        internal static ServerEndpoint Resolve()
        {
            var config = Resources.Load<ClientNetworkConfig>(ClientNetworkConfig.ResourceName);
            var defaultHost = config != null ? config.Host : ClientNetworkConfig.DefaultHost;
            var defaultPort = config != null ? config.Port : ClientNetworkConfig.DefaultPort;
            if (config == null)
            {
                Debug.LogWarning(
                    $"[Fantasy] 未找到 ClientNetworkConfig，使用默认地址 {defaultHost}:{defaultPort}");
            }

            // 命令行没有覆盖时直接使用配置资产中的默认地址。
            if (!TryReadCommandLineValue(out var rawValue))
            {
                var configured = new ServerEndpoint(defaultHost, defaultPort);
                Debug.Log($"[Fantasy] Server endpoint {configured}");
                return configured;
            }

            // 命令行值合法时优先使用，非法时保留配置默认值避免启动崩溃。
            if (TryParse(rawValue, out var parsed))
            {
                Debug.Log($"[Fantasy] Server endpoint {parsed} (command line)");
                return parsed;
            }

            Debug.LogWarning(
                $"[Fantasy] 无效的 -server 参数 \"{rawValue}\"，回退到 {defaultHost}:{defaultPort}");
            return new ServerEndpoint(defaultHost, defaultPort);
        }

        // 查找最后一个 -server 参数并读取其后的值。
        private static bool TryReadCommandLineValue(out string value)
        {
            var arguments = Environment.GetCommandLineArgs();
            for (var i = arguments.Length - 1; i >= 0; i--)
            {
                if (!string.Equals(arguments[i], ArgumentName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                value = i + 1 < arguments.Length ? arguments[i + 1] : string.Empty;
                return true;
            }

            value = string.Empty;
            return false;
        }

        // 校验并解析 host:port 形式的服务器地址。
        private static bool TryParse(string value, out ServerEndpoint endpoint)
        {
            endpoint = default;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var trimmed = value.Trim();
            var separator = trimmed.LastIndexOf(':');
            if (separator <= 0 || separator >= trimmed.Length - 1)
            {
                return false;
            }

            var host = trimmed.Substring(0, separator).Trim();
            var portText = trimmed.Substring(separator + 1).Trim();
            if (host.Length == 0 ||
                host.IndexOf(':') >= 0 ||
                Uri.CheckHostName(host) == UriHostNameType.Unknown)
            {
                return false;
            }

            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
                port < 1 ||
                port > 65535)
            {
                return false;
            }

            endpoint = new ServerEndpoint(host, port);
            return true;
        }
    }
}
