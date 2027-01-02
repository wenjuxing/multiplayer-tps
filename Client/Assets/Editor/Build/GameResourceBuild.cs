// 为 Windows 和 Android 构建 GameAssets 热更新资源并发布到项目资源目录。
using System;
using System.Collections.Generic;
using System.IO;
using FPSGame.Client;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

// 统一封装 YooAsset 3.0.7 资源构建、Collector 校验和平台发布目录复制。
internal static class GameResourceBuild
{
    // 唯一资源包名称。
    internal const string PackageName = ClientResourceConfig.DefaultPackageName;

    // 面板使用的默认业务资源版本。
    internal const string DefaultResourceVersion = "0.1.0-r1";

    // 内置资源配置路径，读取平台兼容版本和包名。
    private const string ResourceConfigAssetPath = "Assets/Fantasy/Resources/ClientResourceConfig.asset";

    // Unity 工程内的 YooAsset 临时构建根目录，位于 Client/Build 下。
    private const string StagingRootRelative = "Build/YooAsset";

    // 仓库根目录下的资源 CDN 发布目录。
    private const string CdnRootRelative = "Build/ResourceCDN";

    // 收集器必须使用的资源根目录。
    private const string GameAssetsCollectPath = "Assets/GameAssets";

    // 最近一次资源构建摘要，供出包面板显示。
    internal static string LastBuildSummary { get; private set; } = string.Empty;

    // 构建指定平台的资源包，默认发布到该平台约定的 CDN 目录。
    internal static bool BuildForTarget(BuildTarget buildTarget, string resourceVersion)
    {
        return BuildResources(buildTarget, resourceVersion, string.Empty);
    }

    // 构建指定平台资源并发布到调用方指定目录或平台默认 CDN 目录。
    internal static bool BuildResources(BuildTarget buildTarget, string resourceVersion,
        string remoteOutputRoot)
    {
        LastBuildSummary = string.Empty;
        string normalizedVersion = resourceVersion != null ? resourceVersion.Trim() : string.Empty;
        if (string.IsNullOrEmpty(normalizedVersion))
        {
            return Fail("资源版本不能为空");
        }

        if (!IsSupportedTarget(buildTarget))
        {
            return Fail($"不支持的资源构建目标: {buildTarget}");
        }

        ClientResourceConfig resourceConfig = LoadResourceConfig();
        if (resourceConfig == null)
        {
            return Fail($"未找到资源配置: {ResourceConfigAssetPath}");
        }

        if (!string.Equals(resourceConfig.PackageName, PackageName, StringComparison.Ordinal))
        {
            return Fail($"资源配置包名应为 {PackageName}，实际为 {resourceConfig.PackageName}");
        }

        string validationError;
        if (!ValidateCollector(resourceConfig, out validationError))
        {
            return Fail(validationError);
        }

        string stagingRoot = FPSGameBuild.ToAbsolute(StagingRootRelative);
        string targetStagingRoot = Path.Combine(stagingRoot, buildTarget.ToString());
        if (!ClearDirectory(targetStagingRoot))
        {
            return Fail($"无法清理资源暂存目录: {targetStagingRoot}");
        }

        try
        {
            ScriptableBuildParameters parameters = CreateBuildParameters(buildTarget, normalizedVersion, stagingRoot);
            ScriptableBuildPipeline pipeline = new ScriptableBuildPipeline();
            BuildResult buildResult = pipeline.Run(parameters, true);
            if (!buildResult.Success)
            {
                return Fail($"YooAsset 资源构建失败 task={buildResult.FailedTask} error={buildResult.ErrorInfo}");
            }

            if (string.IsNullOrEmpty(buildResult.OutputPackageDirectory) ||
                !Directory.Exists(buildResult.OutputPackageDirectory))
            {
                return Fail("YooAsset 构建成功但未找到远端资源输出目录");
            }

            string remoteRoot = ResolveRemoteOutputRoot(buildTarget, resourceConfig, remoteOutputRoot);
            if (!ClearDirectory(remoteRoot))
            {
                return Fail($"无法清理远端资源目录: {remoteRoot}");
            }

            CopyDirectory(buildResult.OutputPackageDirectory, remoteRoot);
            AssetDatabase.Refresh();

            string builtinRoot = Path.Combine(Application.dataPath, "StreamingAssets", "yoo");
            if (!Directory.Exists(builtinRoot) ||
                Directory.GetFiles(builtinRoot, "*", SearchOption.AllDirectories).Length == 0)
            {
                return Fail($"未生成内置资源目录: {builtinRoot}");
            }

            LastBuildSummary = $"{buildTarget} 资源构建完成：{normalizedVersion}";
            Debug.Log($"[ResourceBuild] {LastBuildSummary}\n" +
                      $"  builtin={builtinRoot}\n" +
                      $"  remote={remoteRoot}");
            return true;
        }
        catch (Exception exception)
        {
            return Fail($"资源构建异常: {exception}");
        }
    }

    // 创建显式的 Scriptable Build Pipeline 参数，不依赖 EditorPrefs 中的未跟踪选项。
    private static ScriptableBuildParameters CreateBuildParameters(BuildTarget buildTarget,
        string resourceVersion, string stagingRoot)
    {
        bool uniqueBundleName = BundleCollectorSettingData.Setting.UniqueBundleName;
        string shaderBundleName = DefaultBundlePackRule.CreateShadersPackRuleResult()
            .GetBundleName(PackageName, uniqueBundleName);

        ScriptableBuildParameters parameters = new ScriptableBuildParameters
        {
            BuildOutputRoot = stagingRoot,
            BundledFileRoot = BundleBuilderHelper.GetStreamingAssetsRoot(),
            BuildPipeline = EBuildPipeline.ScriptableBuildPipeline.ToString(),
            BuildBundleType = (int)EBundleType.AssetBundle,
            BuildTarget = buildTarget,
            PackageName = PackageName,
            PackageVersion = resourceVersion,
            PackageNote = "Multiplayer-TPS client resources",
            EnableSharePackRule = true,
            VerifyBuildingResult = true,
            EnableAssetPathValidation = true,
            FileNameStyle = EFileNameStyle.HashName,
            BundledCopyOption = EBundledCopyOption.ClearAndCopyAll,
            BundledCopyParams = string.Empty,
            CompressOption = ECompressOption.LZ4,
            ClearBuildCacheFiles = false,
            UseAssetDependencyDB = true,
            BundleEncryptor = new EncryptionNone(),
            ManifestEncryptor = new ManifestEncryptorNone(),
            ManifestDecryptor = new ManifestDecryptorNone(),
            BuiltinShadersBundleName = shaderBundleName
        };
        return parameters;
    }

    // 校验 Collector 结构以及八个业务地址，防止资源路径变化后生成不可加载的清单。
    private static bool ValidateCollector(ClientResourceConfig resourceConfig, out string error)
    {
        error = string.Empty;
        BundleCollectorSetting setting = BundleCollectorSettingData.Setting;
        if (setting == null || setting.Packages == null || setting.Packages.Count != 1)
        {
            error = "Collector 配置必须且只能包含一个资源包";
            return false;
        }

        try
        {
            setting.CheckAllPackageConfigError();
        }
        catch (Exception exception)
        {
            error = $"Collector 配置校验失败: {exception.Message}";
            return false;
        }

        BundleCollectorPackage package = setting.Packages[0];
        if (!string.Equals(package.PackageName, PackageName, StringComparison.Ordinal) ||
            !package.EnableAddressable || package.Groups == null || package.Groups.Count != 1)
        {
            error = "GameAssets 资源包、寻址开关或分组配置不符合约定";
            return false;
        }

        BundleCollectorGroup group = package.Groups[0];
        if (group.Collectors == null || group.Collectors.Count != 1)
        {
            error = "GameAssets 分组必须且只能包含一个 Collector";
            return false;
        }

        BundleCollector collector = group.Collectors[0];
        if (!string.Equals(collector.CollectPath, GameAssetsCollectPath, StringComparison.Ordinal) ||
            collector.CollectorType != ECollectorType.MainAssetCollector ||
            !string.Equals(collector.AddressRuleName, nameof(GameAssetAddressRule), StringComparison.Ordinal) ||
            !string.Equals(collector.PackRuleName, nameof(PackDirectory), StringComparison.Ordinal) ||
            !string.Equals(collector.FilterRuleName, nameof(CollectAll), StringComparison.Ordinal))
        {
            error = "Collector 必须收集 Assets/GameAssets，并使用显式地址规则与 PackDirectory";
            return false;
        }

        CollectResult collectResult = setting.BeginCollect(
            PackageName, false, true, true);
        Dictionary<string, string> actualAddresses = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = 0; index < collectResult.CollectAssets.Count; index++)
        {
            CollectAssetInfo info = collectResult.CollectAssets[index];
            if (info.CollectorType == ECollectorType.MainAssetCollector &&
                !string.IsNullOrEmpty(info.Address))
            {
                actualAddresses[info.AssetInfo.AssetPath] = info.Address;
            }
        }

        IReadOnlyDictionary<string, string> expectedAddresses = GameAssetAddressRule.ExpectedAddresses;
        if (actualAddresses.Count != expectedAddresses.Count)
        {
            error = $"显式地址数量应为 {expectedAddresses.Count}，实际为 {actualAddresses.Count}";
            return false;
        }

        foreach (KeyValuePair<string, string> pair in expectedAddresses)
        {
            string actualAddress;
            if (!actualAddresses.TryGetValue(pair.Key, out actualAddress) ||
                !string.Equals(actualAddress, pair.Value, StringComparison.Ordinal))
            {
                error = $"资源地址映射不一致 path={pair.Key} expected={pair.Value}";
                return false;
            }
        }

        if (!string.Equals(resourceConfig.PackageName, PackageName, StringComparison.Ordinal))
        {
            error = "运行时资源配置包名与 Collector 不一致";
            return false;
        }

        return true;
    }

    // 从内置资源配置读取兼容版本，用于 Android 远端目录。
    private static ClientResourceConfig LoadResourceConfig()
    {
        return AssetDatabase.LoadAssetAtPath<ClientResourceConfig>(ResourceConfigAssetPath);
    }

    // 判断当前接入支持的平台资源目标。
    private static bool IsSupportedTarget(BuildTarget buildTarget)
    {
        return buildTarget == BuildTarget.StandaloneWindows64 || buildTarget == BuildTarget.Android;
    }

    // 根据平台返回仓库根目录下的默认 CDN 发布目录。
    private static string ResolveRemoteOutputRoot(BuildTarget buildTarget,
        ClientResourceConfig resourceConfig, string remoteOutputRoot)
    {
        if (!string.IsNullOrWhiteSpace(remoteOutputRoot))
        {
            string normalized = remoteOutputRoot.Trim();
            if (Path.IsPathRooted(normalized))
            {
                return Path.GetFullPath(normalized);
            }

            return Path.GetFullPath(Path.Combine(GetRepositoryRoot(), normalized));
        }

        string platformDirectory = buildTarget == BuildTarget.StandaloneWindows64
            ? Path.Combine("Windows64", "dev")
            : Path.Combine("Android", resourceConfig.CompatibilityVersion);
        return Path.Combine(GetRepositoryRoot(), CdnRootRelative, platformDirectory);
    }

    // 获取仓库根目录，客户端工程位于仓库下的 Client 目录。
    private static string GetRepositoryRoot()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
    }

    // 清空并重新创建指定目录。
    private static bool ClearDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }

            Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError($"无法清理目录 {path}: {exception}");
            return false;
        }
    }

    // 递归复制构建输出目录内的全部文件。
    private static void CopyDirectory(string sourceRoot, string destinationRoot)
    {
        string normalizedSource = Path.GetFullPath(sourceRoot);
        string normalizedDestination = Path.GetFullPath(destinationRoot);
        string[] files = Directory.GetFiles(normalizedSource, "*", SearchOption.AllDirectories);
        for (int index = 0; index < files.Length; index++)
        {
            string sourceFile = files[index];
            string relativePath = sourceFile.Substring(normalizedSource.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string destinationFile = Path.Combine(normalizedDestination, relativePath);
            string destinationDirectory = Path.GetDirectoryName(destinationFile);
            if (!string.IsNullOrEmpty(destinationDirectory))
            {
                Directory.CreateDirectory(destinationDirectory);
            }

            File.Copy(sourceFile, destinationFile, true);
        }
    }

    // 记录资源构建错误并返回失败结果。
    private static bool Fail(string message)
    {
        LastBuildSummary = "资源构建失败";
        Debug.LogError($"[ResourceBuild] {message}");
        return false;
    }
}
