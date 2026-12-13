// 初始化本程序集的 Fantasy 注册信息，然后启动服务器主机并等待客户端连接。
using Fantasy.Generated;

await new Game_Server_AssemblyInitializer().Initialize();
Fantasy.Host.Run(args);
