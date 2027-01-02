// 装配单个 1001 角色实例的外观、武器、动画与枪口，并在死亡、复活与销毁时管理其表现生命周期。
using System;
using System.Collections.Generic;
using FPSGame.Shared;
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace FPSGame.Client
{
    // 角色外观绑定器，本地玩家与远端玩家共用同一套装配、动画驱动与清理逻辑。
    public sealed class HeroVisualBinder : IDisposable
    {
        // 判定角色处于移动状态的最低水平速度，单位为米每秒。
        private const float MoveThreshold = 0.1f;

        // 左手 IK 约束权重的过渡时间，单位为秒，沿用旧角色控制器。
        private const float LeftHandIKBlendTime = 0.12f;

        // 站立与奔跑持枪姿势之间的过渡时间，单位为秒，沿用旧角色控制器。
        private const float LeftHandPoseBlendTime = 0.15f;

        // 角色根对象，位置对应移动胶囊中心。
        private GameObject root;

        // 角色根节点的 Transform，缓存后减少每帧查找。
        private Transform rootTransform;

        // 模型偏移节点，向下移动半个胶囊高度使脚底对齐胶囊底面。
        private Transform visualOffset;

        // 角色动画器，播放移动与开火动画。
        private Animator animator;

        // 角色持枪 IK 使用的 RigBuilder。
        private RigBuilder rigBuilder;

        // 角色动画参数组件，控制 Speed、IsRunning 与 Shoot。
        private AnimComp_1001 animComp;

        // 角色外观上的绑定组件，提供 Rig、左手约束与武器挂点。
        private HeroVisualBinding heroBinding;

        // 武器上的绑定组件，提供左手目标、持枪姿势与枪口。
        private WeaponVisualBinding weaponBinding;

        // 持枪姿势求值器，负责左手 IK 权重与姿势混合。
        private CharacterGripPose grip;

        // 当前角色武器枪口，供表现层播放枪口火光与弹道。
        private Transform muzzle;

        // 当前角色的英雄编号，用于错误日志定位。
        private uint heroId;

        // 当前是否存活，死亡时隐藏外观与武器。
        private bool isAlive = true;

        // 当前是否处于奔跑状态，供持枪姿势求值使用。
        private bool running;

        // 是否已经销毁，避免重复释放。
        private bool disposed;

        // 角色是否装配成功，失败后对象不可继续使用。
        public bool IsValid { get; private set; }

        // 当前武器枪口位置，装配失败时为 null。
        public Transform Muzzle => muzzle;

        // 使用共享资源装配指定英雄，失败时记录错误日志并释放已创建的对象。
        public HeroVisualBinder(WorldAssetSet assets, HeroConfig hero, string rootName, float x, float y, float z, float yaw)
        {
            heroId = hero.HeroId;

            try
            {
                // 校验共享加载器与英雄配置，资源未就绪时直接失败。
                if (assets == null || !assets.IsLoaded || assets.HeroCatalog == null ||
                    assets.WeaponPrefab == null || assets.PlayerController == null)
                {
                    Fail("角色资源未加载");
                    return;
                }

                if (!assets.HeroCatalog.TryGetHero(hero.PrefabAddress, out HeroDefinition definition))
                {
                    Fail($"HeroCatalog 中没有角色：{hero.PrefabAddress}");
                    return;
                }

                if (definition.VisualPrefab == null || definition.Avatar == null)
                {
                    Fail($"角色 {hero.PrefabAddress} 缺少外观预制体或 Avatar");
                    return;
                }

                // 创建角色根节点与模型偏移节点，确保模型脚底与移动胶囊底面对齐。
                root = new GameObject(rootName);
                rootTransform = root.transform;
                SetTransform(x, y, z, yaw);

                visualOffset = new GameObject("VisualOffset").transform;
                visualOffset.SetParent(rootTransform, false);
                visualOffset.localPosition = new Vector3(0f, -PlayerMotor.PlayerHeight * 0.5f, 0f);

                // 为根节点添加动画相关组件并绑定共享动画控制器与 Avatar。
                animator = root.AddComponent<Animator>();
                // 关闭根运动，角色位移完全由客户端预测与服务端状态驱动。
                animator.applyRootMotion = false;
                rigBuilder = root.AddComponent<RigBuilder>();
                animComp = root.AddComponent<AnimComp_1001>();
                animator.runtimeAnimatorController = assets.PlayerController;
                animator.avatar = definition.Avatar;
                animComp.InitializeAnimator(animator);

                // 实例化角色外观并校验 HeroVisualBinding 的引用完整性。
                var visualInstance = UnityEngine.Object.Instantiate(definition.VisualPrefab, visualOffset, false);
                visualInstance.name = definition.VisualPrefab.name;
                if (!visualInstance.TryGetComponent(out heroBinding) || !heroBinding.IsValid())
                {
                    Fail($"角色 {hero.PrefabAddress} 外观预制体缺少有效的 HeroVisualBinding");
                    return;
                }

                // 实例化共用武器并校验 WeaponVisualBinding 的引用完整性。
                var weaponInstance = UnityEngine.Object.Instantiate(assets.WeaponPrefab, heroBinding.WeaponMount, false);
                weaponInstance.name = assets.WeaponPrefab.name;
                if (!weaponInstance.TryGetComponent(out weaponBinding) || !weaponBinding.IsValid())
                {
                    Fail("weapon_01_prefab 缺少有效的 WeaponVisualBinding");
                    return;
                }

                // 枪口优先使用特效挂点，缺失时回退到开火点，两者都缺失视为装配失败。
                muzzle = weaponBinding.MuzzleVfxPoint != null ? weaponBinding.MuzzleVfxPoint : weaponBinding.FirePoint;
                if (muzzle == null)
                {
                    Fail("weapon_01_prefab 缺少 MuzzleVfxPoint 与 FirePoint");
                    return;
                }

                // 把左手 IK 约束目标指向武器提供的持枪目标点。
                TwoBoneIKConstraint leftHandConstraint = heroBinding.LeftHandConstraint;
                TwoBoneIKConstraintData ikData = leftHandConstraint.data;
                ikData.target = weaponBinding.LeftHandIKTarget;
                leftHandConstraint.data = ikData;
                if (!leftHandConstraint.IsValid())
                {
                    Fail($"角色 {hero.PrefabAddress} 的左手 TwoBoneIKConstraint 数据无效");
                    return;
                }

                // 配置 Rig 层并重建动画与 IK 约束。
                rigBuilder.layers = new List<RigLayer> { new RigLayer(heroBinding.CharacterRig, true) };
                animator.Rebind();
                if (!rigBuilder.Build())
                {
                    Fail($"角色 {hero.PrefabAddress} 的 RigBuilder.Build() 失败");
                    return;
                }

                // 初始化持枪姿势混合状态，使左手从站立姿势开始。
                grip = new CharacterGripPose();
                grip.Bind(leftHandConstraint, weaponBinding.LeftHandIKTarget, weaponBinding.LeftHandIdleWalkPose, weaponBinding.LeftHandRunPose);
                IsValid = true;
            }
            catch (Exception exception)
            {
                Fail($"装配异常: {exception.Message}");
            }
        }

        // 设置角色根节点位置与绕 Y 轴朝向，根节点位置对应移动胶囊中心。
        public void SetTransform(float x, float y, float z, float yaw)
        {
            if (rootTransform == null)
            {
                return;
            }

            rootTransform.position = new Vector3(x, y, z);
            rootTransform.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
        }

        // 按存活状态显示或隐藏角色与武器，复活时重置动画与持枪姿势。
        public void SetAlive(bool alive)
        {
            if (disposed || !IsValid || isAlive == alive)
            {
                return;
            }

            isAlive = alive;
            if (visualOffset != null)
            {
                visualOffset.gameObject.SetActive(alive);
            }

            // 复活时恢复待机状态并重置左手持枪姿势。
            if (!alive || animComp == null)
            {
                return;
            }

            running = false;
            animComp.SetRunning(false);
            animComp.SetSpeed(0f);
            if (grip != null && heroBinding != null && weaponBinding != null)
            {
                grip.Bind(heroBinding.LeftHandConstraint, weaponBinding.LeftHandIKTarget, weaponBinding.LeftHandIdleWalkPose, weaponBinding.LeftHandRunPose);
            }
        }

        // 按水平速度与朝向驱动走、跑与前进、后退动画参数。
        public void SetLocomotion(Vec3 velocity, float yaw)
        {
            if (disposed || !IsValid || !isAlive || animComp == null)
            {
                return;
            }

            // 水平速度低于阈值时切换为待机动画，速度参数立即归零。
            var planarSpeed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
            if (planarSpeed < MoveThreshold)
            {
                running = false;
                animComp.SetRunning(false);
                animComp.SetSpeed(0f);
                return;
            }

            // 超过走跑中值速度判定为奔跑，并按角色朝向上的投影区分前进与后退。
            running = planarSpeed > (GameConstants.WalkSpeed + GameConstants.RunSpeed) * 0.5f;
            var forward = PlayerMotor.ComputeWishDirection(yaw, 0f, 1f);
            var forwardSpeed = forward.X * velocity.X + forward.Z * velocity.Z;
            var speed = running ? 1f : 0.5f;
            if (forwardSpeed < 0f)
            {
                speed = -speed;
            }

            animComp.SetRunning(running);
            animComp.SetSpeed(speed);
        }

        // 播放本地开火的射击动画，死亡或装配失败时不播放。
        public void PlayShoot()
        {
            if (disposed || !IsValid || !isAlive || animComp == null)
            {
                return;
            }

            animComp.PlayShoot();
        }

        // 每帧推进左手持枪姿势混合，deltaTime 与调用方帧时间保持一致。
        public void Tick(float deltaTime)
        {
            if (disposed || !IsValid || !isAlive || grip == null)
            {
                return;
            }

            // 持枪姿势内部使用 Time.deltaTime 过渡，这里保留 deltaTime 参数统一逐帧驱动接口。
            grip.Tick(running, LeftHandIKBlendTime, LeftHandPoseBlendTime);
        }

        // 销毁角色根对象与其下的外观、武器和 Rig 数据。
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            IsValid = false;

            // 清理 RigBuilder 层与已构建的约束，再销毁根对象及其子物体。
            if (rigBuilder != null)
            {
                rigBuilder.Clear();
                if (rigBuilder.layers != null)
                {
                    rigBuilder.layers.Clear();
                }
            }

            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
            }

            root = null;
            rootTransform = null;
            visualOffset = null;
            animator = null;
            rigBuilder = null;
            animComp = null;
            heroBinding = null;
            weaponBinding = null;
            grip = null;
            muzzle = null;
        }

        // 记录装配失败日志并释放已经创建的临时对象。
        private void Fail(string message)
        {
            Debug.LogError($"[Hero] 装配角色失败 heroId={heroId}: {message}");
            Dispose();
        }
    }
}
