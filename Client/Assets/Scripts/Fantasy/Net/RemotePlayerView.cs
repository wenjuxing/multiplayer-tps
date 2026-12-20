// 表示单个远端玩家在客户端的角色外观视图，负责位置朝向、存活显隐、动画驱动与销毁释放。
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;
using UnityEngine;

namespace FPSGame.Client
{
    // 远端玩家视图，内部复用 HeroVisualBinder 显示 1001 角色与武器。
    public sealed class RemotePlayerView
    {
        // 玩家编号，用于按快照采样。
        public long PlayerId { get; }

        // 最近一次出现在快照中的本地接收时间，用于超时销毁。
        public double LastSeenTime { get; set; }

        // 角色外观绑定器，创建失败时为已释放状态。
        private HeroVisualBinder binder;

        // 使用共享角色资源创建指定玩家的角色视图。
        public RemotePlayerView(long playerId, CharacterAssetLoader assets, HeroConfig hero, float x, float y, float z, float yaw)
        {
            PlayerId = playerId;
            binder = new HeroVisualBinder(assets, hero, $"RemoteHero_{playerId}", x, y, z, yaw);
        }

        // 用插值结果设置角色根节点位置与绕 Y 轴朝向。
        public void SetTransform(float x, float y, float z, float yaw)
        {
            if (binder != null)
            {
                binder.SetTransform(x, y, z, yaw);
            }
        }

        // 按快照中的存活状态显示或隐藏远端角色与武器。
        public void SetAlive(bool alive)
        {
            if (binder != null)
            {
                binder.SetAlive(alive);
            }
        }

        // 按快照速度与朝向驱动远端走、跑与前进、后退动画。
        public void SetLocomotion(Vec3 velocity, float yaw)
        {
            if (binder != null)
            {
                binder.SetLocomotion(velocity, yaw);
            }
        }

        // 每帧推进远端角色持枪姿势混合。
        public void Tick(float deltaTime)
        {
            if (binder != null)
            {
                binder.Tick(deltaTime);
            }
        }

        // 销毁角色与武器实例并释放绑定器引用。
        public void Dispose()
        {
            if (binder != null)
            {
                binder.Dispose();
                binder = null;
            }
        }

        // 使用 URP Lit 模板材质创建独立材质实例并设置颜色，供命中点特效复用。
        public static Material CreateMaterial(Color color)
        {
            var template = Resources.Load<Material>("CapsuleBase");
            var created = new Material(template);
            created.color = color;
            return created;
        }
    }
}
