// 在 Game Scene 创建时建立世界模拟并注册逻辑与快照计时器，销毁时停止计时器。
using System.Diagnostics;
using Fantasy;
using Fantasy.Assembly;
using Fantasy.Tasks;
using FPSGame.Server.Accounts;
using FPSGame.Shared;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.World
{
    // 绑定 Game Scene 生命周期的模拟驱动，v1 单 Scene 用静态属性暴露当前模拟。
    [Collectible("Game")]
    public sealed class GameSceneLifecycle : SceneLifecycle
    {
        // 逻辑时钟轮询间隔，按真实经过时间累计驱动精确 30 Hz 逻辑步进。
        private const long LogicPollIntervalMs = 5;

        // 快照发送间隔，20 Hz。
        private const long SnapshotIntervalMs = 50;

        // 单次轮询最多累计的真实时间，避免长时间卡顿后集中补发大量逻辑帧。
        private const double MaxLogicCatchUpSeconds = 0.25;

        // 共享逻辑步长，与服务端模拟和客户端预测使用的固定步长一致。
        private static readonly double LogicStepSeconds = 1.0 / GameConstants.TickRate;

        // 当前世界模拟，供登录处理器、输入处理器与断线清理访问。
        public static WorldSimulation? Simulation { get; private set; }

        // 当前账号服务，供登录处理器校验账号密码；配置缺失或初始化失败时为 null。
        public static AccountService? Accounts { get; private set; }

        // 保存逻辑计时器编号，销毁时用于停止。
        private long logicTimerId;

        // 保存快照计时器编号，销毁时用于停止。
        private long snapshotTimerId;

        // 测量逻辑时钟经过的真实时间，用于累计固定步长。
        private readonly Stopwatch logicClock = Stopwatch.StartNew();

        // 上一次轮询时的逻辑时钟时间戳，单位为秒。
        private double lastLogicPollSeconds;

        // 尚未消费的累计时间，单位为秒。
        private double logicAccumulatorSeconds;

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
            var simulation = new WorldSimulation(collision, data.enemySpawns);
            Simulation = simulation;
            Accounts = AccountServiceFactory.CreateFromEnvironment();
            lastLogicPollSeconds = logicClock.Elapsed.TotalSeconds;
            logicAccumulatorSeconds = 0.0;
            logicTimerId = scene.TimerScheduler.RepeatedTimer(LogicPollIntervalMs, UpdateLogic);
            snapshotTimerId = scene.TimerScheduler.RepeatedTimer(SnapshotIntervalMs, simulation.TickSnapshot);
            var enemySpawnCount = data.enemySpawns != null ? data.enemySpawns.Count : 0;
            Log.Info($"[World] simulation started boxes={collision.BoxCount} capsules={collision.CapsuleCount} " +
                     $"enemySpawns={enemySpawnCount} logic={GameConstants.TickRate}Hz snapshot={SnapshotIntervalMs}ms");
            await FTask.CompletedTask;
        }

        // 按真实经过时间累计并执行固定 30 Hz 逻辑 tick，避免毫秒定时器造成 tick 速率偏差。
        private void UpdateLogic()
        {
            var now = logicClock.Elapsed.TotalSeconds;
            var elapsed = now - lastLogicPollSeconds;
            lastLogicPollSeconds = now;

            // 长时间卡顿后限制单次补帧时间，避免一次性补发过多逻辑 tick。
            if (elapsed > MaxLogicCatchUpSeconds)
            {
                elapsed = MaxLogicCatchUpSeconds;
            }

            logicAccumulatorSeconds += elapsed;
            while (logicAccumulatorSeconds >= LogicStepSeconds)
            {
                logicAccumulatorSeconds -= LogicStepSeconds;
                Simulation?.TickLogic();
            }
        }

        // 停止两个周期计时器并清理当前模拟引用。
        protected override async FTask OnDestroy(Scene scene)
        {
            scene.TimerScheduler.Remove(logicTimerId);
            scene.TimerScheduler.Remove(snapshotTimerId);
            Simulation = null;
            Accounts = null;
            Log.Info("[World] simulation stopped");
            await FTask.CompletedTask;
        }
    }
}
