// 定义双端共用的武器数值配置，禁止引用 Unity 或网络框架 API。
namespace FPSGame.Shared.Config
{
    // 保存单把武器的伤害、射速、射程与弹药参数，服务端与客户端读取同一份数值。
    public sealed class WeaponConfig
    {
        // 当前版本唯一武器使用的默认配置，数值与服务端 T10 实现保持一致。
        public static WeaponConfig Default { get; } = new WeaponConfig(25f, 0.15f, 100f, 30, 2f);

        // 每发子弹对玩家造成的伤害。
        public float Damage { get; }

        // 两次开火之间的最短间隔，单位为秒。
        public float FireInterval { get; }

        // 射线命中的最大距离，单位为米。
        public float Range { get; }

        // 单个弹匣可容纳的子弹数量。
        public int MagazineSize { get; }

        // 打空弹匣后自动换弹所需的时间，单位为秒。
        public float ReloadSeconds { get; }

        // 按给定数值创建武器配置，外部通过 Default 或后续配置表获取实例。
        private WeaponConfig(float damage, float fireInterval, float range, int magazineSize, float reloadSeconds)
        {
            Damage = damage;
            FireInterval = fireInterval;
            Range = range;
            MagazineSize = magazineSize;
            ReloadSeconds = reloadSeconds;
        }
    }
}
