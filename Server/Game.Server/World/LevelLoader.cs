// 从服务端输出目录读取关卡 JSON，并构建不依赖 Unity 的碰撞数据。
using System;
using System.IO;
using System.Text.Json;
using FPSGame.Shared.Level;

namespace FPSGame.Server.World
{
    // 负责定位、反序列化和校验关卡文件。
    public static class LevelLoader
    {
        // 双端 JSON 都使用公共字段，因此必须开启 IncludeFields。
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        // 最近一次成功加载的关卡，供后续场景生命周期复用。
        public static LevelCollision? Current { get; private set; }

        // 最近一次成功解析的原始关卡数据，供共享碰撞世界构建使用。
        public static LevelData? CurrentData { get; private set; }

        // 读取指定关卡并打印加载结果，文件缺失或内容无效时抛出异常。
        public static LevelCollision Load(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                throw new ArgumentException("Scene name must not be empty.", nameof(sceneName));
            }

            // 关卡文件随 csproj 复制到输出目录的 Data/Levels 下。
            var path = Path.Combine(AppContext.BaseDirectory, "Data", "Levels", $"{sceneName}.json");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Level file not found: {path}", path);
            }

            LevelData? data;
            try
            {
                data = JsonSerializer.Deserialize<LevelData>(File.ReadAllText(path), JsonOptions);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Level file is invalid: {path}", exception);
            }

            if (data == null)
            {
                throw new InvalidDataException($"Level file is empty: {path}");
            }

            var level = LevelCollision.FromLevel(data);
            Current = level;
            CurrentData = data;

            // 加载发生在 Fantasy 主机启动前，直接写控制台避免依赖尚未初始化的日志系统。
            Console.WriteLine($"Level {level.SceneName} loaded: boxes={level.Boxes.Count} capsules={level.Capsules.Count} " +
                              $"spawn=({level.Spawn.X:0.###},{level.Spawn.Y:0.###},{level.Spawn.Z:0.###})");
            return level;
        }
    }
}
