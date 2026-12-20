// 提供客户端和服务端出包与构建自检
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

public class FPSGameBuildWindow : EditorWindow
{
    // 构建输出路径和启动场景，与出包文档保持一致

    public const string ProjectRoot = FPSGameBuild.ProjectRoot;
    public const string ServerOutputDir = FPSGameBuild.ServerOutputDir;
    public const string ServerExeName = FPSGameBuild.ServerExeName;
    public const string ClientOutputDir = FPSGameBuild.ClientOutputDir;
    public const string ClientExeName = FPSGameBuild.ClientExeName;
    public const string BootScenePath = FPSGameBuild.BootScenePath;

    // 保存出包面板选项的编辑器配置键

    private const string PrefDevClient = "FPSGame_Y1.DevClient";
    private const string PrefOpenFolder = "FPSGame_Y1.OpenFolder";

    private static readonly Vector2 WindowMinSize = new Vector2(430f, 560f);

    private Vector2 _scroll;

    //  菜单项

    // 打开出包面板
    [MenuItem("Tools/FPSGame-Y1/出包面板 %#b", false, 1)]
    public static void OpenWindow()
    {
        FPSGameBuildWindow w = GetWindow<FPSGameBuildWindow>(false, "出包", true);
        w.minSize = WindowMinSize;
        w.Show();
    }

    // 用默认配置构建 Windows 客户端
    [MenuItem("Tools/FPSGame-Y1/打包客户端 (Windows) %#c", false, 20)]
    public static void MenuBuildClient()
    {
        BuildClient(new BuildConfig());
    }

    // 用默认配置构建 Linux 服务端
    [MenuItem("Tools/FPSGame-Y1/打包服务端 (Linux Server) %#s", false, 21)]
    public static void MenuBuildServer()
    {
        BuildServer(new BuildConfig());
    }

    // 用默认配置依次构建服务端和客户端
    [MenuItem("Tools/FPSGame-Y1/双端同时出包 (客户端+服务端) %#d", false, 22)]
    public static void MenuBuildBoth()
    {
        BuildBoth(new BuildConfig());
    }

    // 创建并打开出包输出目录
    [MenuItem("Tools/FPSGame-Y1/打开出包输出目录", false, 60)]
    public static void MenuOpenBuildDir()
    {
        string dir = FPSGameBuild.ToAbsolute("Build");
        Directory.CreateDirectory(dir);
        EditorUtility.RevealInFinder(dir);
    }

    //  出包参数

    // 保留编辑器菜单和脚本调用使用的配置入口。
    public class BuildConfig : FPSGameBuildConfig {
    }

    // 构建 Windows 客户端并刷新面板摘要。
    public static bool BuildClient(BuildConfig cfg) {
        return RunBuild(FPSGameBuild.BuildClient, cfg);
    }

    // 构建 Linux 专用服务端并刷新面板摘要。
    public static bool BuildServer(BuildConfig cfg) {
        return RunBuild(FPSGameBuild.BuildServer, cfg);
    }

    // 依次构建 Linux 服务端和 Windows 客户端并刷新面板摘要。
    public static bool BuildBoth(BuildConfig cfg) {
        return RunBuild(FPSGameBuild.BuildBoth, cfg);
    }

    // 执行构建入口并更新已打开面板的构建结果。
    private static bool RunBuild(Func<FPSGameBuildConfig, bool> build, BuildConfig cfg) {
        bool success = build(cfg);
        RepaintAllWindows();
        return success;
    }

    //  面板 UI

    // 设定出包面板的最小尺寸
    private void OnEnable()
    {
        minSize = WindowMinSize;
    }

    // 绘制出包面板的可滚动内容
    private void OnGUI()
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        // 绘制出包与自检区
        DrawBuildSection();
        EditorGUILayout.Space(8);

        DrawDiagnosticsSection();

        EditorGUILayout.EndScrollView();
    }

    // 绘制出包配置、构建按钮和结果
    private void DrawBuildSection()
    {
        EditorGUILayout.LabelField("① 出包", EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            // 读取和保存出包面板选项
            bool devClient = EditorPrefs.GetBool(PrefDevClient, true);
            bool devClientNew = EditorGUILayout.ToggleLeft(
                "Development Build（排障用，正式包请取消勾选）", devClient);
            if (devClientNew != devClient)
                EditorPrefs.SetBool(PrefDevClient, devClientNew);

            bool reveal = EditorPrefs.GetBool(PrefOpenFolder, true);
            bool revealNew = EditorGUILayout.ToggleLeft("出包完成后打开 Build 目录", reveal);
            if (revealNew != reveal)
                EditorPrefs.SetBool(PrefOpenFolder, revealNew);

            EditorGUILayout.Space(6);

            // 将当前面板选项整理为一次构建的参数
            BuildConfig cfg = new BuildConfig
            {
                Development = devClientNew,
                RevealAfterBuild = revealNew,
                AllowSwitchPlatform = true,
            };

            // 显示客户端、服务端和双端出包入口
            string clientPath = ClientOutputDir + "/" + ClientExeName;
            string serverPath = ServerOutputDir + "/" + ServerExeName;

            if (GUILayout.Button(new GUIContent("只出客户端（Windows）\n" + clientPath,
                    "StandaloneWindows64 / Player，输出到 " + clientPath), GUILayout.Height(44)))
                BuildClient(cfg);

            if (GUILayout.Button(new GUIContent("只出服务端（Linux Server）\n" + serverPath,
                    "StandaloneLinux64 / Server，Mono，输出到 " + serverPath + "，之后用 Tools/deploy/deploy.ps1 发布"),
                    GUILayout.Height(44)))
                BuildServer(cfg);

            Color oldBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.6f, 0.85f, 1f);
            if (GUILayout.Button(new GUIContent("双端同时出包（服务端 → 客户端）",
                    "先 Linux Server 再 Windows 客户端，自动切换构建平台，一次点完"), GUILayout.Height(52)))
                BuildBoth(cfg);
            GUI.backgroundColor = oldBg;

            EditorGUILayout.Space(4);

            // 显示当前平台、场景列表和上次构建结果
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.LabelField("当前平台", EditorUserBuildSettings.activeBuildTarget.ToString());
                EditorGUILayout.LabelField("Standalone 子目标",
                    EditorUserBuildSettings.standaloneBuildSubtarget.ToString());
                EditorGUILayout.LabelField("场景列表", string.Join(", ", FPSGameBuild.GetEnabledScenes()));
                EditorGUILayout.LabelField("启动场景", BootScenePath);
                if (!string.IsNullOrEmpty(FPSGameBuild.LastBuildSummary))
                    EditorGUILayout.LabelField("上次出包", FPSGameBuild.LastBuildSummary);
            }
        }
    }

    // 绘制进程占用、输出目录等自检工具
    private void DrawDiagnosticsSection()
    {
        EditorGUILayout.LabelField("② 自检", EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            // 显示残留进程并提供结束操作
            string[] running = FPSGameBuild.GetRunningGameProcessNames();
            if (running.Length == 0)
                EditorGUILayout.LabelField("残留进程", "无");
            else
            {
                EditorGUILayout.LabelField("残留进程", string.Join(", ", running));
                if (GUILayout.Button("结束这些进程"))
                    FPSGameBuild.KillGameProcesses();
            }

            if (GUILayout.Button("打开输出目录"))
                MenuOpenBuildDir();
        }
    }

    //  小工具

    // 刷新全部已打开的出包面板
    private static void RepaintAllWindows()
    {
        FPSGameBuildWindow[] windows = Resources.FindObjectsOfTypeAll<FPSGameBuildWindow>();
        for (int i = 0; i < windows.Length; i++)
            windows[i].Repaint();
    }

}
