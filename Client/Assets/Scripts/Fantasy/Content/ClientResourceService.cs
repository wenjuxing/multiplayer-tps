// 管理应用级 YooAsset 初始化、版本检查、清单加载、资源下载和缓存生命周期。
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using YooAsset;

namespace FPSGame.Client
{
    // 应用级资源服务，只创建 GameAssets 包并在断线重连之间保持可用。
    public sealed class ClientResourceService : IDisposable
    {
        // 下载器同时下载的最大文件数。
        private const int DownloadMaxConcurrency = 10;

        // 单个文件下载失败后的重试次数。
        private const int DownloadRetryCount = 3;

        // 请求版本和加载清单的超时时间，单位为秒。
        private const int RequestTimeoutSeconds = 60;

        // 当前资源配置。
        private ClientResourceConfig config;

        // 当前唯一资源包。
        private ResourcePackage package;

        // 当前正在执行的下载器，用于退出时取消。
        private ResourceDownloaderOperation activeDownloader;

        // 下载器报告的错误，用于最终失败信息。
        private string downloadError = string.Empty;

        // 是否已释放应用级资源服务。
        private bool disposed;

        // 当前启动资源阶段。
        public ClientResourceStage Stage { get; private set; } = ClientResourceStage.NotStarted;

        // 当前阶段进度，范围为 0 到 1。
        public float Progress { get; private set; }

        // 当前资源包版本。
        public string PackageVersion { get; private set; } = string.Empty;

        // 本次更新需要下载的总字节数。
        public long TotalDownloadBytes { get; private set; }

        // 本次更新已经下载的字节数。
        public long CurrentDownloadBytes { get; private set; }

        // 本次更新需要下载的文件总数。
        public int TotalDownloadCount { get; private set; }

        // 本次更新已经下载的文件数。
        public int CurrentDownloadCount { get; private set; }

        // 最近一次失败的原因，成功时为空字符串。
        public string LastError { get; private set; } = string.Empty;

        // 当前已初始化的资源包，未就绪时为 null。
        public ResourcePackage Package => package;

        // 资源包是否已完成启动检查并可供单局加载。
        public bool IsReady => Stage == ClientResourceStage.Ready && package != null;

        // 启动或重试应用级资源包初始化和更新检查。
        public async Task<bool> InitializeAsync()
        {
            if (disposed)
            {
                return false;
            }

            if (IsReady)
            {
                return true;
            }

            try
            {
                LastError = string.Empty;
                downloadError = string.Empty;
                SetStage(ClientResourceStage.InitializingPackage);
                config = Resources.Load<ClientResourceConfig>(ClientResourceConfig.ResourceName);
                if (config == null)
                {
                    return Fail("未找到内置客户端资源配置");
                }

                if (!YooAssets.IsInitialized)
                {
                    YooAssets.Initialize();
                }

                bool prepared = await PreparePackageAsync(config.PackageName);
                if (!prepared || disposed)
                {
                    return false;
                }

                SetStage(ClientResourceStage.InitializingPackage);
                InitializePackageOptions initializeOptions = CreateInitializeOptions(config);
                InitializePackageOperation initializeOperation = package.InitializePackageAsync(initializeOptions);
                await initializeOperation;
                if (disposed)
                {
                    return false;
                }

                if (initializeOperation.Status != EOperationStatus.Succeeded)
                {
                    return Fail($"资源包初始化失败: {initializeOperation.Error}");
                }

                SetStage(ClientResourceStage.RequestingVersion);
                RequestPackageVersionOperation versionOperation = package.RequestPackageVersionAsync();
                await versionOperation;
                if (disposed)
                {
                    return false;
                }

                if (versionOperation.Status != EOperationStatus.Succeeded)
                {
                    return Fail($"请求资源版本失败: {versionOperation.Error}");
                }

                PackageVersion = versionOperation.PackageVersion;
                SetStage(ClientResourceStage.LoadingManifest);
                LoadPackageManifestOptions manifestOptions = new LoadPackageManifestOptions(
                    PackageVersion, RequestTimeoutSeconds);
                LoadPackageManifestOperation manifestOperation = package.LoadPackageManifestAsync(manifestOptions);
                await manifestOperation;
                if (disposed)
                {
                    return false;
                }

                if (manifestOperation.Status != EOperationStatus.Succeeded)
                {
                    return Fail($"加载资源清单失败: {manifestOperation.Error}");
                }

                ResourceDownloaderOptions downloaderOptions =
                    new ResourceDownloaderOptions(DownloadMaxConcurrency, DownloadRetryCount);
                ResourceDownloaderOperation downloader = package.CreateResourceDownloader(downloaderOptions);
                if (downloader.TotalDownloadCount == 0)
                {
                    return CompleteWithoutDownload();
                }

                return await DownloadResourcesAsync(downloader);
            }
            catch (Exception exception)
            {
                return Fail($"资源初始化异常: {exception}");
            }
        }

        // 释放应用级资源包，调用前必须先释放全部单局资源句柄。
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            DetachDownloader();
            package = null;
            if (YooAssets.IsInitialized)
            {
                YooAssets.Destroy();
            }
        }

        // 清理失败或旧资源包并创建全新的 GameAssets 包，保留 YooAsset 缓存文件。
        private async Task<bool> PreparePackageAsync(string packageName)
        {
            ResourcePackage existingPackage;
            if (YooAssets.TryGetPackage(packageName, out existingPackage))
            {
                if (existingPackage.InitializeStatus == EOperationStatus.Processing)
                {
                    return Fail("资源包仍在初始化，暂时无法重试");
                }

                DestroyPackageOperation destroyOperation = existingPackage.DestroyPackageAsync();
                await destroyOperation;
                if (disposed)
                {
                    return false;
                }

                if (destroyOperation.Status != EOperationStatus.Succeeded)
                {
                    return Fail($"清理旧资源包失败: {destroyOperation.Error}");
                }

                YooAssets.RemovePackage(packageName);
            }

            package = YooAssets.CreatePackage(packageName);
            return true;
        }

        // 根据运行环境创建编辑器模拟或 Player 联机初始化参数。
        private InitializePackageOptions CreateInitializeOptions(ClientResourceConfig resourceConfig)
        {
#if UNITY_EDITOR
            PackageBuildResult buildResult = EditorSimulateBuildInvoker.Build(
                resourceConfig.PackageName, (int)EBundleType.VirtualAssetBundle);
            FileSystemParameters editorFileSystem =
                FileSystemParameters.CreateDefaultEditorFileSystemParameters(buildResult.PackageRootDirectory);
            editorFileSystem.AddParameter(EFileSystemParameter.AsyncSimulateMinFrame, 1);
            editorFileSystem.AddParameter(EFileSystemParameter.AsyncSimulateMaxFrame, 3);

            EditorSimulateModeOptions editorOptions = new EditorSimulateModeOptions
            {
                EditorFileSystemParameters = editorFileSystem
            };
            return editorOptions;
#else
            string defaultRoot;
            string fallbackRoot;
            GetRemoteRoots(resourceConfig, out defaultRoot, out fallbackRoot);

            RemoteService remoteService = new RemoteService(defaultRoot, fallbackRoot);
            FileSystemParameters builtinFileSystem =
                FileSystemParameters.CreateDefaultBuiltinFileSystemParameters();
            builtinFileSystem.AddParameter(EFileSystemParameter.CopyBuiltinPackageManifest, true);

            FileSystemParameters cacheFileSystem =
                FileSystemParameters.CreateDefaultSandboxFileSystemParameters(remoteService);
            cacheFileSystem.AddParameter(EFileSystemParameter.DownloadMaxConcurrency, 5);
            cacheFileSystem.AddParameter(EFileSystemParameter.DownloadMaxRequestPerFrame, 1);
            cacheFileSystem.AddParameter(EFileSystemParameter.DownloadWatchdogTimeout, 10);

            HostPlayModeOptions hostOptions = new HostPlayModeOptions
            {
                BuiltinFileSystemParameters = builtinFileSystem,
                CacheFileSystemParameters = cacheFileSystem
            };
            return hostOptions;
#endif
        }

        // 根据运行平台拼接包含平台和兼容版本的远端资源根地址。
        private static void GetRemoteRoots(ClientResourceConfig resourceConfig,
            out string defaultRoot, out string fallbackRoot)
        {
            string suffix;
            if (Application.platform == RuntimePlatform.Android)
            {
                suffix = $"/Android/{resourceConfig.CompatibilityVersion}";
                defaultRoot = resourceConfig.AndroidDefaultHost + suffix;
                fallbackRoot = resourceConfig.AndroidFallbackHost + suffix;
                return;
            }

            if (Application.platform == RuntimePlatform.WindowsPlayer)
            {
                suffix = "/Windows64/dev";
                defaultRoot = resourceConfig.WindowsDefaultHost + suffix;
                fallbackRoot = resourceConfig.WindowsFallbackHost + suffix;
                return;
            }

            throw new PlatformNotSupportedException($"当前平台不支持 YooAsset Host 模式: {Application.platform}");
        }

        // 下载全部更新文件并持续刷新启动界面使用的下载进度。
        private async Task<bool> DownloadResourcesAsync(ResourceDownloaderOperation downloader)
        {
            activeDownloader = downloader;
            activeDownloader.DownloadProgressChanged += HandleDownloadProgressChanged;
            activeDownloader.DownloadError += HandleDownloadError;
            TotalDownloadBytes = downloader.TotalDownloadBytes;
            TotalDownloadCount = downloader.TotalDownloadCount;
            CurrentDownloadBytes = 0;
            CurrentDownloadCount = 0;
            SetStage(ClientResourceStage.Downloading);

            try
            {
                downloader.StartDownload();
                await downloader;
            }
            finally
            {
                DetachDownloader();
            }

            if (disposed)
            {
                return false;
            }

            if (downloader.Status != EOperationStatus.Succeeded)
            {
                string error = !string.IsNullOrEmpty(downloadError) ? downloadError : downloader.Error;
                return Fail($"下载资源失败: {error}");
            }

            Progress = 1f;
            CurrentDownloadBytes = TotalDownloadBytes;
            CurrentDownloadCount = TotalDownloadCount;
            Stage = ClientResourceStage.Ready;
            Debug.Log($"[Resource] ready package={config.PackageName} version={PackageVersion} " +
                      $"downloadedBytes={TotalDownloadBytes} downloadedFiles={TotalDownloadCount}");
            return true;
        }

        // 完成不需要下载文件的启动检查并记录资源就绪日志。
        private bool CompleteWithoutDownload()
        {
            Progress = 1f;
            TotalDownloadBytes = 0;
            CurrentDownloadBytes = 0;
            TotalDownloadCount = 0;
            CurrentDownloadCount = 0;
            Stage = ClientResourceStage.Ready;
            Debug.Log($"[Resource] ready package={config.PackageName} version={PackageVersion} " +
                      "downloadedBytes=0 downloadedFiles=0");
            return true;
        }

        // 处理下载器进度事件并更新可观察进度字段。
        private void HandleDownloadProgressChanged(DownloadProgressChangedEventArgs args)
        {
            Progress = Mathf.Clamp01(args.Progress);
            TotalDownloadBytes = args.TotalDownloadBytes;
            CurrentDownloadBytes = args.CurrentDownloadBytes;
            TotalDownloadCount = args.TotalDownloadCount;
            CurrentDownloadCount = args.CurrentDownloadCount;
        }

        // 记录下载器首次报告的文件错误，最终由操作状态统一返回失败。
        private void HandleDownloadError(DownloadErrorEventArgs args)
        {
            if (string.IsNullOrEmpty(downloadError))
            {
                downloadError = $"{args.FileName}: {args.ErrorInfo}";
            }
        }

        // 解除下载器事件订阅并清空活动下载器引用。
        private void DetachDownloader()
        {
            if (activeDownloader != null)
            {
                activeDownloader.DownloadProgressChanged -= HandleDownloadProgressChanged;
                activeDownloader.DownloadError -= HandleDownloadError;
                activeDownloader.CancelDownload();
                activeDownloader = null;
            }
        }

        // 切换到新的启动阶段并重置当前阶段进度。
        private void SetStage(ClientResourceStage stage)
        {
            Stage = stage;
            Progress = 0f;
        }

        // 记录一次启动失败并将服务切换到可重试错误状态。
        private bool Fail(string message)
        {
            if (disposed)
            {
                return false;
            }

            LastError = message;
            Progress = 0f;
            Stage = ClientResourceStage.Failed;
            Debug.LogError($"[Resource] {message}");
            return false;
        }

        // 为 YooAsset 提供默认和备用两个按优先级排列的远端地址。
        private sealed class RemoteService : IRemoteService
        {
            // 主资源服务器根地址。
            private readonly string defaultRoot;

            // 备用资源服务器根地址。
            private readonly string fallbackRoot;

            // 保存当前平台的主备资源根地址。
            public RemoteService(string defaultRoot, string fallbackRoot)
            {
                this.defaultRoot = defaultRoot;
                this.fallbackRoot = fallbackRoot;
            }

            // 返回远端候选文件地址，主地址优先于备用地址。
            public IReadOnlyList<string> GetRemoteUrls(string fileName)
            {
                List<string> urls = new List<string>(2);
                urls.Add($"{defaultRoot}/{fileName}");
                if (!string.Equals(defaultRoot, fallbackRoot, StringComparison.Ordinal))
                {
                    urls.Add($"{fallbackRoot}/{fileName}");
                }

                return urls;
            }
        }
    }
}
