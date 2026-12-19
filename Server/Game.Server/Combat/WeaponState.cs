// 记录单个玩家武器的弹药、射速冷却与换弹状态，v1 使用服务端固定数值。
using System;

namespace FPSGame.Server.Combat
{
    // 服务端武器状态，所有参数在 T10 固定，T12 改为读取共享配置。
    public sealed class WeaponState
    {
        // 射程，单位为米。
        public const float Range = 100f;

        // 单发对玩家造成的伤害。
        public const float Damage = 25f;

        // 两次开火之间的最短间隔，单位为秒。
        public const float FireInterval = 0.15f;

        // 弹匣容量。
        public const int MagazineSize = 30;

        // 换弹所需时间，单位为秒。
        public const float ReloadSeconds = 2f;

        // 错误码：未登录或世界模拟不可用。
        public const uint ErrorNotLoggedIn = 2000;

        // 错误码：玩家已死亡。
        public const uint ErrorDead = 2001;

        // 错误码：射速冷却未结束。
        public const uint ErrorCooldown = 2002;

        // 错误码：弹药不足或正在换弹。
        public const uint ErrorNoAmmo = 2003;

        // 错误码：开火射线参数无效。
        public const uint ErrorInvalidRequest = 2004;

        // 当前弹匣内剩余子弹数。
        public int Ammo { get; private set; } = MagazineSize;

        // 上次成功开火的服务端时间戳，单位为秒。
        private double lastFireTime = double.NegativeInfinity;

        // 换弹完成的服务端时间戳，0 表示当前没有在换弹。
        private double reloadCompleteTime;

        // 当前是否正在换弹。
        public bool IsReloading => reloadCompleteTime > 0.0;

        // 按服务端时钟检查换弹是否完成，完成后补满弹匣。
        public void Update(double nowSeconds)
        {
            if (reloadCompleteTime > 0.0 && nowSeconds >= reloadCompleteTime)
            {
                Ammo = MagazineSize;
                reloadCompleteTime = 0.0;
            }
        }

        // 校验冷却与弹药，通过时扣除一发并返回 true；校验失败时输出错误码且不扣弹药。
        public bool TryConsume(double nowSeconds, out uint errorCode)
        {
            Update(nowSeconds);

            // 冷却未结束时优先返回射速错误，不消耗弹药。
            if (nowSeconds - lastFireTime < FireInterval)
            {
                errorCode = ErrorCooldown;
                return false;
            }

            // 弹匣为空说明正在换弹，换弹期间拒绝开火。
            if (Ammo <= 0)
            {
                errorCode = ErrorNoAmmo;
                return false;
            }

            Ammo--;
            lastFireTime = nowSeconds;

            // 打空弹匣后自动开始换弹。
            if (Ammo == 0)
            {
                reloadCompleteTime = nowSeconds + ReloadSeconds;
            }

            errorCode = 0;
            return true;
        }

        // 复活时重置弹药、冷却与换弹状态。
        public void Reset()
        {
            Ammo = MagazineSize;
            lastFireTime = double.NegativeInfinity;
            reloadCompleteTime = 0.0;
        }
    }
}
