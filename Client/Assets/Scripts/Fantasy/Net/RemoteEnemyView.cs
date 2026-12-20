// 表示单个远端敌人在客户端的视图，负责位置朝向、状态动画、攻击触发与销毁释放。
using FPSGame.Shared.AI;
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;

namespace FPSGame.Client
{
    // 远端敌人视图，内部复用 EnemyVisualBinder 显示 enemy_01 外观与动画。
    public sealed class RemoteEnemyView
    {
        // 判定敌人正在移动的最小采样位移，单位为米。
        private const float MoveThreshold = 0.005f;

        // 敌人编号，用于按快照采样。
        public long EnemyId { get; }

        // 当前渲染位置，供事件特效定位使用。
        public Vec3 Position { get; private set; }

        // 最近一次渲染位置，用于判断是否在移动。
        private Vec3 lastPosition;

        // 最近一次快照状态，供移动判定使用。
        private EnemyStateType state = EnemyStateType.Idle;

        // 敌人外观绑定器，创建失败时为已释放状态。
        private EnemyVisualBinder binder;

        // 使用共享敌人资源创建指定敌人的视图。
        public RemoteEnemyView(long enemyId, CharacterAssetLoader assets, EnemyConfig config, float x, float y, float z, float yaw)
        {
            EnemyId = enemyId;
            Position = new Vec3(x, y, z);
            lastPosition = Position;
            binder = new EnemyVisualBinder(assets, config, $"RemoteEnemy_{enemyId}", x, y, z, yaw);
        }

        // 用插值后的快照采样更新位置、朝向、移动判定与状态动画。
        public void ApplySample(EnemySnapshotData sample)
        {
            var nextPosition = new Vec3(sample.X, sample.Y, sample.Z);
            var delta = nextPosition - lastPosition;
            var moved = delta.X * delta.X + delta.Z * delta.Z > MoveThreshold * MoveThreshold;
            Position = nextPosition;
            lastPosition = nextPosition;
            state = (EnemyStateType)sample.State;

            if (binder != null)
            {
                binder.SetTransform(sample.X, sample.Y, sample.Z, sample.Yaw);
                // 追击状态下即使单帧位移较小也按移动处理，避免插值抖动导致行走动画闪烁。
                var moving = state == EnemyStateType.Chase || moved;
                binder.SetState(state, moving);
            }
        }

        // 触发一次攻击动画，死亡或视图无效时忽略。
        public void PlayAttack()
        {
            if (binder != null)
            {
                binder.PlayAttack();
            }
        }

        // 销毁敌人外观并释放绑定器引用。
        public void Dispose()
        {
            if (binder != null)
            {
                binder.Dispose();
                binder = null;
            }
        }
    }
}
