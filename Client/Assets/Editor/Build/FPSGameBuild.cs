// 执行 Windows 与 Android 客户端的 Unity 构建流程。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

// 保存一次构建需要的选项
public class FPSGameBuildConfig
{
    // 是否生成调试用的开发构建
    public bool Development;

    // 构建成功后是否打开输出目录
    public bool RevealAfterBuild;

    // 是否允许自动切换平台并重新导入资源
    public bool AllowSwitchPlatform = true;

    // 本次出包使用的业务资源版本
    public string ResourceVersion = GameResourceBuild.DefaultResourceVersion;
}

internal static class FPSGameBuild {
    // Windows 与 Android 客户端构建使用的场景和产物路径。
    internal const string ProjectRoot = ".";
    internal const string ClientOutputDir = "Build/WindowsClient";
    internal const string AndroidOutputDir = "Build/AndroidClient";
    internal const string ClientExeName = "Multiplayer-TPS.exe";
    internal const string AndroidApkName = "Multiplayer-TPS.apk";
    internal const string BootScenePath = "Assets/Scenes/FantasyMain.unity";

    // 检查和结束残留进程时使用相同的游戏进程名。
    private static readonly string[] GameProcessNames = { "Multiplayer-TPS", "FPSGame-Y1", "FPSGame_Y1" };

    // 最近一次构建的结果，由出包面板显示。
    internal static string LastBuildSummary { get; private set; } = "";

    //  出包主流程

    // 构建 Windows 客户端
    internal static bool BuildClient(FPSGameBuildConfig cfg)
    {
        return RunSingle("Windows 客户端", cfg,
            BuildTarget.StandaloneWindows64, StandaloneBuildSubtarget.Player,
            ClientOutputDir, ClientExeName);
    }

    // 构建 Android APK 客户端，不生成 App Bundle。
    internal static bool BuildAndroidClient(FPSGameBuildConfig cfg)
    {
        return RunSingle("Android APK 客户端", cfg,
            BuildTarget.Android, StandaloneBuildSubtarget.Player,
            AndroidOutputDir, AndroidApkName);
    }

    // 只构建 Windows 平台资源，不执行 Player 出包。
    internal static bool BuildWindowsResources(FPSGameBuildConfig cfg)
    {
        return BuildResourcesOnly("Windows 资源", cfg, BuildTarget.StandaloneWindows64);
    }

    // 只构建 Android 平台资源，不执行 Player 出包。
    internal static bool BuildAndroidResources(FPSGameBuildConfig cfg)
    {
        return BuildResourcesOnly("Android 资源", cfg, BuildTarget.Android);
    }

    // 执行单个构建目标的检查、出包和汇总

    private static bool RunSingle(string label, FPSGameBuildConfig cfg,
        BuildTarget target, StandaloneBuildSubtarget subtarget, string outputDir, string exeName)
    {
        // 先执行共同的构建前检查
        if (!PrepareShared(cfg, label, target == BuildTarget.StandaloneWindows64))
            return false;

        // 切换平台并先构建当前平台资源，再构建 Player 并汇总结果
        double t0 = EditorApplication.timeSinceStartup;
        bool targetReady = EnsureBuildTarget(target, subtarget, cfg.AllowSwitchPlatform);
        bool resourcesReady = targetReady && GameResourceBuild.BuildForTarget(target, cfg.ResourceVersion);
        bool ok = resourcesReady && RunSingleCore(label, cfg, target, subtarget, outputDir, exeName);
        FinishShared(t0, ok ? label + " 出包完成。" : label + " 出包失败。", ok, cfg);
        return ok;
    }

    // 只执行指定平台的资源构建并输出统一摘要。
    private static bool BuildResourcesOnly(string label, FPSGameBuildConfig cfg, BuildTarget target)
    {
        if (!PrepareShared(cfg, label, false))
            return false;

        double t0 = EditorApplication.timeSinceStartup;
        bool ok = GameResourceBuild.BuildForTarget(target, cfg.ResourceVersion);
        string message = ok ? label + " 构建完成。" : label + " 构建失败。";
        FinishShared(t0, message, ok, cfg);
        return ok;
    }

    // 检查编辑器、场景和输出文件占用
    private static bool PrepareShared(FPSGameBuildConfig cfg, string label, bool checkWindowsProcesses)
    {
        // 播放、编译或导入期间跳过构建
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("无法出包",
                "正在 Play 模式（或正准备进入 Play 模式），请先停止运行再出包。", "好");
            return false;
        }

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            Debug.LogWarning("[出包] Unity 还在编译/导入中，稍等一下再点。");
            return false;
        }

        // 确认至少有一个场景启用了构建
        if (GetEnabledScenes().Length == 0)
        {
            EditorUtility.DisplayDialog("无法出包",
                "Build Settings 里一个启用的场景都没有。\n请确认 Assets/Scenes/FantasyMain.unity 已勾选且排在第 0 位。", "好");
            return false;
        }

        // 检查残留进程，用户确认后结束以解除占用
        if (checkWindowsProcesses)
        {
            string[] running = GetRunningGameProcessNames();
            if (running.Length > 0)
            {
                bool kill = EditorUtility.DisplayDialog("有旧进程还在跑",
                    "检测到本工程的 Windows 客户端进程仍在运行：\n\n    " + string.Join(", ", running) + "\n\n" +
                    "不结束它们，Unity 会报 “Copying the file failed: 另一个程序正在使用此文件”。\n\n" +
                    "要现在结束这些进程吗？（调试中的客户端会直接关掉）",
                    "结束进程并继续", "我自己去关");

                if (!kill)
                    return false;

                KillGameProcesses();
            }
        }

        Debug.Log("[出包] 开始：" + label + " | Development=" + cfg.Development);
        return true;
    }

    // 记录构建结果并按选项显示输出
    private static void FinishShared(double t0, string message, bool ok, FPSGameBuildConfig cfg)
    {
        double elapsedSeconds = EditorApplication.timeSinceStartup - t0;
        LastBuildSummary = string.Format("{0} 用时 {1:F1}s", message, elapsedSeconds);

        // 构建成功时刷新资源，按配置打开输出目录
        if (ok)
        {
            AssetDatabase.Refresh();
            Debug.Log("[出包] " + LastBuildSummary);

            if (cfg.RevealAfterBuild)
            {
                string dir = ToAbsolute("Build");
                Directory.CreateDirectory(dir);
                EditorUtility.RevealInFinder(dir);
            }
        }
        else
        {
            Debug.LogError("[出包] " + LastBuildSummary);
        }

    }

    // 按指定平台构建单个目标并读取构建报告

    private static bool RunSingleCore(string label, FPSGameBuildConfig cfg,
        BuildTarget target, StandaloneBuildSubtarget subtarget,
        string outputDir, string exeName)
    {
        // 准备输出路径、场景列表和构建参数
        string absDir = ToAbsolute(outputDir);
        Directory.CreateDirectory(absDir);
        string location = Path.Combine(absDir, exeName).Replace('\\', '/');

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = GetEnabledScenes(),
            locationPathName = location,
            target = target,
            targetGroup = BuildPipeline.GetBuildTargetGroup(target),
            subtarget = IsStandalone(target) ? (int)subtarget : 0,
            options = cfg.Development ? BuildOptions.Development : BuildOptions.None,
        };

        // 执行构建并在结束后关闭进度条
        BuildReport report;
        try
        {
            EditorUtility.DisplayProgressBar("出包中", label + " → " + outputDir, 0.5f);
            report = BuildPipeline.BuildPlayer(options);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        // 根据构建报告记录错误或成功信息
        if (report == null)
        {
            Debug.LogError("[出包] " + label + "：BuildPipeline 返回 null（目标平台模块可能没装）。");
            return false;
        }

        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded) {
            Debug.LogError(string.Format(
                "[出包] {0} 失败：result={1} errors={2} warnings={3}\n{4}",
                label, summary.result, summary.totalErrors,
                summary.totalWarnings, summary.outputPath));
            return false;
        }

        Debug.Log(string.Format(
            "[出包] {0} 成功 → {1}\n        大小 {2} | 错误 {3} | 警告 {4} | 耗时 {5:F1}s",
            label, summary.outputPath, FormatBytes(summary.totalSize),
            summary.totalErrors, summary.totalWarnings,
            summary.totalTime.TotalSeconds));
        return true;
    }

    // 按需切换到目标客户端平台并设置 Player 子目标与打包格式
    private static bool EnsureBuildTarget(BuildTarget target, StandaloneBuildSubtarget subtarget, bool allowSwitch)
    {
        // 禁止切平台时检查当前平台是否匹配
        if (!allowSwitch && EditorUserBuildSettings.activeBuildTarget != target)
        {
            Debug.LogError(string.Format(
                "[出包] 当前激活平台是 {0}，目标是 {1}，但没有允许自动切换平台。",
                EditorUserBuildSettings.activeBuildTarget, target));
            return false;
        }

        // Windows 客户端始终使用 Player 子目标
        if (IsStandalone(target))
            EditorUserBuildSettings.standaloneBuildSubtarget = subtarget;

        // Android 当前只生成 APK，不生成 Play Store 使用的 AAB。
        if (target == BuildTarget.Android)
            EditorUserBuildSettings.buildAppBundle = false;

        if (EditorUserBuildSettings.activeBuildTarget == target)
            return true;

        if (!allowSwitch)
            return false;

        // 切换平台并在结束后关闭进度条
        string from = EditorUserBuildSettings.activeBuildTarget.ToString();
        Debug.Log(string.Format(
            "[出包] 切换构建平台 {0} → {1}（首次切换会重新导入资源，可能要几分钟）", from, target));

        bool switched;
        try
        {
            EditorUtility.DisplayProgressBar("切换平台", from + " → " + target, 0.5f);
            switched = EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildPipeline.GetBuildTargetGroup(target), target);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        if (!switched)
        {
            Debug.LogError(string.Format(
                "[出包] 切换平台失败：{0} → {1}。请确认 Unity Hub 已安装 {2} 构建模块。",
                from, target, GetRequiredModuleName(target)));
            return false;
        }

        // 平台切换成功后重新设置被重置的子目标
        if (IsStandalone(target))
            EditorUserBuildSettings.standaloneBuildSubtarget = subtarget;
        if (target == BuildTarget.Android)
            EditorUserBuildSettings.buildAppBundle = false;

        return true;
    }

    // 判断是否为当前支持的 Windows 客户端构建平台
    private static bool IsStandalone(BuildTarget t)
    {
        return t == BuildTarget.StandaloneWindows64;
    }

    // 返回错误提示中需要安装的 Unity 构建模块名称。
    private static string GetRequiredModuleName(BuildTarget target)
    {
        return target == BuildTarget.Android ? "Android Player" : "Windows 64 位 Player";
    }

    // 读取构建设置中已启用的场景路径
    internal static string[] GetEnabledScenes()
    {
        List<string> list = new List<string>();
        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        for (int i = 0; i < scenes.Length; i++)
        {
            if (scenes[i] != null && scenes[i].enabled)
                list.Add(scenes[i].path);
        }
        return list.ToArray();
    }

    //  进程占用检测

    // 统计运行中的游戏进程名称和数量
    internal static string[] GetRunningGameProcessNames()
    {
        List<string> names = new List<string>();
        foreach (string processName in GameProcessNames) {
            try
            {
                Process[] ps = Process.GetProcessesByName(processName);
                if (ps.Length > 0)
                    names.Add(processName + " x" + ps.Length);
            }
            catch (Exception)
            {
                // 进程查询失败时继续检查其他进程名称
            }
        }

        return names.ToArray();
    }

    // 结束检测到的游戏进程以解除文件占用
    internal static void KillGameProcesses()
    {
        foreach (string processName in GameProcessNames) {
            try
            {
                foreach (Process process in Process.GetProcessesByName(processName)) {
                    process.Kill();
                    Debug.Log("[出包] 已结束进程 " + process.Id + " (" + processName + ")");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[出包] 结束进程 " + processName + " 失败：" + e.Message);
            }
        }
    }

    // 将项目相对路径转为完整路径
    internal static string ToAbsolute(string relative)
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        return Path.GetFullPath(Path.Combine(projectRoot, relative));
    }

    // 将构建大小转换为适合显示的单位
    private static string FormatBytes(ulong bytes)
    {
        double b = bytes;
        if (b >= 1024.0 * 1024.0 * 1024.0) return (b / (1024.0 * 1024.0 * 1024.0)).ToString("F2") + " GB";
        if (b >= 1024.0 * 1024.0) return (b / (1024.0 * 1024.0)).ToString("F1") + " MB";
        if (b >= 1024.0) return (b / 1024.0).ToString("F1") + " KB";
        return b.ToString("F0") + " B";
    }
}
