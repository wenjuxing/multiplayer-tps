// 输出共享参数并确认服务端控制台骨架可以独立运行。
using FPSGame.Shared;

Console.WriteLine($"TickRate={GameConstants.TickRate}");
Console.WriteLine($"SnapshotRate={GameConstants.SnapshotRate}");
Console.WriteLine($"MaxPlayers={GameConstants.MaxPlayers}");
Console.WriteLine($"WalkSpeed={GameConstants.WalkSpeed}");
Console.WriteLine($"RunSpeed={GameConstants.RunSpeed}");
Console.WriteLine($"Gravity={GameConstants.Gravity}");
Console.WriteLine($"GroundStick={GameConstants.GroundStick}");
Console.WriteLine("Server skeleton ready");
