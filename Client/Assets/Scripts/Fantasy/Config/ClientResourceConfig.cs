// 保存客户端热更新资源包名称、兼容版本和不同平台的资源服务器地址。
using UnityEngine;

namespace FPSGame.Client
{
    // 内置资源配置，位于 Resources 中，在 YooAsset 初始化前读取。
    [CreateAssetMenu(fileName = "ClientResourceConfig", menuName = "FPSGame/Client Resource Config")]
    public sealed class ClientResourceConfig : ScriptableObject
    {
        // 默认资源包名称，与 YooAsset Collector 配置保持一致。
        public const string DefaultPackageName = "GameAssets";

        // 默认客户端兼容版本，Android 远端目录使用该值。
        public const string DefaultCompatibilityVersion = "0.1";

        // Windows 本地测试默认资源主机。
        public const string DefaultWindowsHost = "http://127.0.0.1:8000";

        // Windows 默认备用资源主机。
        public const string DefaultWindowsFallbackHost = "http://localhost:8000";

        // Android 模拟器访问宿主机时使用的默认资源主机。
        public const string DefaultAndroidHost = "http://10.0.2.2:8000";

        // Android 默认备用资源主机。
        public const string DefaultAndroidFallbackHost = "http://127.0.0.1:8000";

        // Resources 目录中的配置资产名。
        public const string ResourceName = "ClientResourceConfig";

        // Inspector 中配置的 YooAsset 资源包名称。
        [SerializeField] private string packageName = DefaultPackageName;

        // Inspector 中配置的客户端兼容版本。
        [SerializeField] private string compatibilityVersion = DefaultCompatibilityVersion;

        // Windows 主资源服务器根地址。
        [SerializeField] private string windowsDefaultHost = DefaultWindowsHost;

        // Windows 备用资源服务器根地址。
        [SerializeField] private string windowsFallbackHost = DefaultWindowsFallbackHost;

        // Android 主资源服务器根地址。
        [SerializeField] private string androidDefaultHost = DefaultAndroidHost;

        // Android 备用资源服务器根地址。
        [SerializeField] private string androidFallbackHost = DefaultAndroidFallbackHost;

        // 去除配置空白后的资源包名称，缺失时回退默认包名。
        public string PackageName => NormalizeText(packageName, DefaultPackageName);

        // 去除配置空白后的兼容版本，缺失时回退默认版本。
        public string CompatibilityVersion => NormalizeText(compatibilityVersion, DefaultCompatibilityVersion);

        // 去除尾部斜杠后的 Windows 主资源主机。
        public string WindowsDefaultHost => NormalizeHost(windowsDefaultHost, DefaultWindowsHost);

        // 去除尾部斜杠后的 Windows 备用资源主机。
        public string WindowsFallbackHost => NormalizeHost(windowsFallbackHost, DefaultWindowsFallbackHost);

        // 去除尾部斜杠后的 Android 主资源主机。
        public string AndroidDefaultHost => NormalizeHost(androidDefaultHost, DefaultAndroidHost);

        // 去除尾部斜杠后的 Android 备用资源主机。
        public string AndroidFallbackHost => NormalizeHost(androidFallbackHost, DefaultAndroidFallbackHost);

        // 统一清理必填文本字段，空白时返回默认值。
        private static string NormalizeText(string value, string defaultValue)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return defaultValue;
            }

            return value.Trim();
        }

        // 清理资源主机地址并移除末尾斜杠，避免拼接平台路径时重复分隔符。
        private static string NormalizeHost(string value, string defaultValue)
        {
            string normalized = NormalizeText(value, defaultValue);
            return normalized.TrimEnd('/');
        }
    }
}
