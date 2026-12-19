// 定义双端共用的英雄基础配置，禁止引用 Unity 或网络框架 API。
namespace FPSGame.Shared.Config
{
    // 保存单个英雄的编号、外观资源键与血量上限，服务端结算与客户端表现读取同一份配置。
    public sealed class HeroConfig
    {
        // 当前版本默认英雄编号，登录响应与角色装配使用该编号。
        public const uint DefaultHeroId = 1001u;

        // 当前版本唯一英雄的默认配置。
        public static HeroConfig Default { get; } = new HeroConfig(DefaultHeroId, "hero_01", 100f);

        // 英雄编号，用于登录响应同步与客户端查找外观。
        public uint HeroId { get; }

        // HeroCatalog 中的角色键，用于查找外观预制体与骨骼 Avatar。
        public string PrefabAddress { get; }

        // 英雄满血时的血量上限。
        public float MaxHealth { get; }

        // 按给定数值创建英雄配置，外部通过 Default 或 TryGet 获取实例。
        private HeroConfig(uint heroId, string prefabAddress, float maxHealth)
        {
            HeroId = heroId;
            PrefabAddress = prefabAddress;
            MaxHealth = maxHealth;
        }

        // 按英雄编号查找配置，v1 只有 1001，未知编号返回失败且不使用硬编码数值兜底。
        public static bool TryGet(uint heroId, out HeroConfig config)
        {
            if (heroId == Default.HeroId)
            {
                config = Default;
                return true;
            }

            config = null!;
            return false;
        }
    }
}
