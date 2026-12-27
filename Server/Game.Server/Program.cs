// 初始化程序集的 Fantasy 注册信息，加载关卡碰撞，然后启动控制台服务并等待客户端连接。
using Fantasy.Generated;
using FPSGame.Server.World;

await new Game_Server_AssemblyInitializer().Initialize();

// 关卡文件缺失或损坏时直接退出，避免以空关卡启动后出现难以定位的移动问题。
try
{
    LevelLoader.Load("FantasyArena");
}
catch (Exception exception)
{
    Console.Error.WriteLine($"[Level] load failed: {exception}");
    Environment.ExitCode = 1;
    return;
}

Fantasy.Host.Run(args);
