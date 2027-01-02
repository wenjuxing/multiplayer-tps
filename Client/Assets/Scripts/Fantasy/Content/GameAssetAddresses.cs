// 定义客户端热更新资源包中允许业务代码直接加载的显式地址。
namespace FPSGame.Client
{
    // 集中保存八个显式地址，供运行时加载和编辑器收集规则共同使用。
    public static class GameAssetAddresses
    {
        // 角色外观目录。
        public const string HeroCatalog = "catalog/hero";

        // 敌人外观目录。
        public const string EnemyCatalog = "catalog/enemy";

        // 共用武器预制体。
        public const string Weapon01Prefab = "weapon/weapon_01";

        // 玩家动画控制器。
        public const string PlayerController = "animation/player";

        // 敌人动画控制器。
        public const string EnemyController = "animation/enemy_01";

        // 主场景准星精灵。
        public const string CrosshairSprite = "ui/crosshair";

        // 开火与命中特效模板。
        public const string ShotEffectPrefab = "vfx/shot_effect";

        // 对局临时材质使用的基础材质。
        public const string CapsuleBaseMaterial = "material/capsule_base";
    }
}
