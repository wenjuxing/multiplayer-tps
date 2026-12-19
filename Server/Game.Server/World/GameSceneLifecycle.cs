// 在 Game Scene 创建时建立世界模拟并注册逻辑与快照计时器，销毁时停止计时器。
using Fantasy;
using Fantasy.Assembly;
using Fantasy.Tasks;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.World
{
    // 绑定 Game Scene 生命周期的模拟驱动，v1 单 Scene 用静态属性暴露当前模拟。
    [Collectible("Game")]
    public sealed class GameSceneLifecycle : SceneLifecycle
    {
        // 逻辑 tick 间隔，约 30 Hz。
        private const long LogicIntervalMs = 33;

        // 快照发送间隔，20 Hz。
        private const long SnapshotIntervalMs = 50;

        // 当前世界模拟，供登录处理器、输入处理器与断线清理访问。
        public static WorldSimulation? Simulation { get; private set; }

        // 保存逻辑计时器编号，销毁时用于停止。
        private long logicTimerId;

        // 保存快照计时器编号，销毁时用于停止。
        private long snapshotTimerId;

        // 创建共享碰撞世界与世界模拟，并注册两个周期计时器。
        protected override async FTask OnCreate(Scene scene)
        {
            var data = LevelLoader.CurrentData;
            if (data == null)
            {
                Log.Error("[World] level data not loaded, simulation disabled");
                await FTask.CompletedTask;
                return;
            }

            var collision = CollisionWorld.FromLevel(data);
            var simulation = new WorldSimulation(collision);
            Simulation = simulation;
            logicTimerId = scene.TimerScheduler.RepeatedTimer(LogicIntervalMs, simulation.TickLogic);
            snapshotTimerId = scene.TimerScheduler.RepeatedTimer(SnapshotIntervalMs, simulation.TickSnapshot);
            Log.Info($"[World] simulation started boxes={collision.BoxCount} capsules={collision.CapsuleCount} " +
                     $"logic={LogicIntervalMs}ms snapshot={SnapshotIntervalMs}ms");
            await FTask.CompletedTask;
        }

        // 停止两个周期计时器并清理当前模拟引用。
        protected override async FTask OnDestroy(Scene scene)
        {
            scene.TimerScheduler.Remove(logicTimerId);
            scene.TimerScheduler.Remove(snapshotTimerId);
            Simulation = null;
            Log.Info("[World] simulation stopped");
            await FTask.CompletedTask;
        }
    }
}
