// 装配单个敌人的外观、动画控制器与脚底偏移，并在状态变化、攻击与销毁时管理其表现生命周期。
using System;
using FPSGame.Shared.AI;
using FPSGame.Shared.Config;
using UnityEngine;

namespace FPSGame.Client
{
    // 敌人外观绑定器，由远端敌人视图创建和销毁，不参与任何 AI 计算。
    public sealed class EnemyVisualBinder : IDisposable
    {
        // 敌人 Animator 参数名哈希，避免每帧字符串查找。
        private static readonly int WalkingHash = Animator.StringToHash("Walking");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int AttackHash = Animator.StringToHash("Attack");

        // 敌人根对象，位置对应敌人胶囊中心。
        private GameObject root;

        // 敌人根节点的 Transform，缓存后减少每帧查找。
        private Transform rootTransform;

        // 模型偏移节点，向下移动半个敌人胶囊高度使脚底对齐刷新点。
        private Transform visualOffset;

        // 敌人动画器，播放待机、行走、攻击与死亡动画。
        private Animator animator;

        // 当前敌人的类型键，用于错误日志定位。
        private string enemyId;

        // 当前是否已播放死亡动画，死亡后不再切换行走或触发攻击。
        private bool dead;

        // 当前是否处于行走状态，用于避免重复写入 Animator 参数。
        private bool walking;

        // 是否已经销毁，避免重复释放。
        private bool disposed;

        // 是否装配成功，失败后对象不可继续使用。
        public bool IsValid { get; private set; }

        // 使用共享角色与敌人资源装配指定敌人，失败时记录 [Enemy] 错误并释放已创建对象。
        public EnemyVisualBinder(CharacterAssetLoader assets, EnemyConfig config, string rootName, float x, float y, float z, float yaw)
        {
            enemyId = config != null ? config.EnemyId : string.Empty;

            try
            {
                // 校验加载器、敌人目录、动画控制器与敌人配置。
                if (assets == null || !assets.IsLoaded || assets.EnemyCatalog == null ||
                    assets.EnemyController == null || config == null)
                {
                    Fail("敌人资源未加载");
                    return;
                }

                // 按敌人类型键查找外观预制体与 Avatar。
                if (!assets.EnemyCatalog.TryGetEnemy(config.EnemyId, out EnemyDefinition definition))
                {
                    Fail($"EnemyCatalog 中没有敌人：{config.EnemyId}");
                    return;
                }

                if (definition.VisualPrefab == null || definition.Avatar == null)
                {
                    Fail($"敌人 {config.EnemyId} 缺少外观预制体或 Avatar");
                    return;
                }

                // 创建敌人根节点与模型偏移节点，使模型脚底与刷新点对齐。
                root = new GameObject(rootName);
                rootTransform = root.transform;
                SetTransform(x, y, z, yaw);

                visualOffset = new GameObject("VisualOffset").transform;
                visualOffset.SetParent(rootTransform, false);
                visualOffset.localPosition = new Vector3(0f, -config.EnemyHeight * 0.5f, 0f);

                // 根节点挂 Animator，绑定敌人专用控制器与 Avatar，关闭根运动。
                animator = root.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.runtimeAnimatorController = assets.EnemyController;
                animator.avatar = definition.Avatar;

                // 实例化敌人外观并重绑定动画。
                var visualInstance = UnityEngine.Object.Instantiate(definition.VisualPrefab, visualOffset, false);
                visualInstance.name = definition.VisualPrefab.name;
                animator.Rebind();
                IsValid = true;
            }
            catch (Exception exception)
            {
                Fail($"装配异常: {exception.Message}");
            }
        }

        // 设置敌人根节点位置与绕 Y 轴朝向，根节点位置对应胶囊中心。
        public void SetTransform(float x, float y, float z, float yaw)
        {
            if (rootTransform == null)
            {
                return;
            }

            rootTransform.position = new Vector3(x, y, z);
            rootTransform.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
        }

        // 按快照状态与是否移动驱动行走与死亡动画，死亡后保持死亡状态。
        public void SetState(EnemyStateType state, bool moving)
        {
            if (disposed || !IsValid || animator == null)
            {
                return;
            }

            // 死亡状态只设置一次 Death 参数并关闭行走。
            if (state == EnemyStateType.Dead)
            {
                if (!dead)
                {
                    dead = true;
                    walking = false;
                    animator.SetBool(WalkingHash, false);
                    animator.SetBool(DeathHash, true);
                }

                return;
            }

            if (dead)
            {
                return;
            }

            // 存活时只有待机或追击且实际移动才播放行走动画，攻击与待机时停止行走。
            var shouldWalk = moving && (state == EnemyStateType.Idle || state == EnemyStateType.Chase);
            if (walking != shouldWalk)
            {
                walking = shouldWalk;
                animator.SetBool(WalkingHash, shouldWalk);
            }
        }

        // 触发一次攻击动画，死亡或装配失败时不播放。
        public void PlayAttack()
        {
            if (disposed || !IsValid || animator == null || dead)
            {
                return;
            }

            animator.SetTrigger(AttackHash);
        }

        // 销毁敌人根对象与外观，释放所有引用。
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            IsValid = false;

            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
            }

            root = null;
            rootTransform = null;
            visualOffset = null;
            animator = null;
        }

        // 记录装配失败日志并释放已经创建的临时对象。
        private void Fail(string message)
        {
            Debug.LogError($"[Enemy] 装配敌人失败 enemyId={enemyId}: {message}");
            Dispose();
        }
    }
}
