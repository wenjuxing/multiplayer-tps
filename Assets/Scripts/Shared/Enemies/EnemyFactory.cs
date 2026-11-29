// 按敌人 ID 从资源包装配敌人外观，并管理装配会话的资源引用
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

internal sealed class EnemyFactory
{
    // 敌人资源包与包内目录名
    const string EnemyBundle = "enemys";
    const string EnemyCatalogAsset = "EnemyCatalog";

    // 记录本次会话持有的资源包引用
    readonly HashSet<string> requestedBundles = new HashSet<string>(StringComparer.Ordinal);
    AssetBundleManager bundleManager;
    // 复用当前会话的资源加载任务
    Task<LoadedAssets> loadedAssetsTask;
    // 区分会话，拦截旧会话尚未完成的装配
    int generation;
    bool sessionActive;

    // 保存已加载的敌人目录
    sealed class LoadedAssets
    {
        public EnemyCatalog Catalog;
    }

    // 为敌人根对象装配目录中的外观和动画
    internal async Task AssembleAsync(GameObject enemy, string enemyId, Func<bool> isCurrent = null) {
        if (enemy == null)
            throw new ArgumentNullException(nameof(enemy));

        int assemblyGeneration = BeginSession();
        try {
            // 等待本次会话的资源与目录
            LoadedAssets assets = await GetLoadedAssetsAsync(assemblyGeneration);
            EnsureGeneration(assemblyGeneration);
            if (isCurrent != null && !isCurrent())
                return;

            // 读取并检查指定敌人的外观配置
            if (!assets.Catalog.TryGetEnemy(enemyId, out EnemyDefinition definition))
                throw new KeyNotFoundException($"EnemyCatalog 中没有敌人 ID：{enemyId}");
            if (definition.VisualPrefab == null || definition.Avatar == null)
                throw new InvalidOperationException($"敌人 {enemyId} 缺少视觉预制体或 Avatar。");

            // 获取根节点动画，控制器由根预制体提供
            if (!enemy.TryGetComponent(out Animator animator))
                throw new InvalidOperationException("敌人根预制体缺少 Animator。");
            if (animator.runtimeAnimatorController == null)
                throw new InvalidOperationException("敌人根预制体的 Animator 缺少 AnimatorController。");

            // 绑定骨骼后挂载视觉，再重绑定动画
            animator.avatar = definition.Avatar;
            GameObject visual = null;
            try {
                visual = UnityEngine.Object.Instantiate(definition.VisualPrefab, enemy.transform, false);
                visual.name = definition.VisualPrefab.name;
                animator.Rebind();
            } catch {
                // 装配失败时销毁临时视觉
                if (visual != null)
                    UnityEngine.Object.Destroy(visual);
                throw;
            }

            EnsureGeneration(assemblyGeneration);
        } catch {
            // 已失败的加载任务不能留在会话缓存里阻塞后续生成
            if (generation == assemblyGeneration && loadedAssetsTask != null && loadedAssetsTask.IsFaulted)
                ReleaseSessionAssets();
            throw;
        }
    }

    // 获取/启动资源加载任务
    async Task<LoadedAssets> GetLoadedAssetsAsync(int loadGeneration) {
        EnsureGeneration(loadGeneration);
        if (loadedAssetsTask == null)
            loadedAssetsTask = LoadAssetsAsync(loadGeneration);

        return await loadedAssetsTask;
    }

    // 加载AB包和返回敌人目录
    async Task<LoadedAssets> LoadAssetsAsync(int loadGeneration) {
        // 记录包引用并等待资源包加载完成
        bundleManager = AssetBundleManager.GetInstance();
        requestedBundles.Add(EnemyBundle);
        await bundleManager.LoadBundleAsync(EnemyBundle);
        EnsureGeneration(loadGeneration);

        // 从包内读取敌人目录
        EnemyCatalog catalog = await bundleManager.LoadAssetAsync<EnemyCatalog>(EnemyBundle, EnemyCatalogAsset);
        EnsureGeneration(loadGeneration);
        if (catalog == null)
            throw new InvalidOperationException("敌人目录未能从 AB 包加载。");

        return new LoadedAssets { Catalog = catalog };
    }

    // 按需开启资源会话并返回会话编号
    int BeginSession() {
        if (!sessionActive) {
            sessionActive = true;
            generation++;
        }

        return generation;
    }

    // 会话已结束或已切换时取消旧操作
    void EnsureGeneration(int expectedGeneration) {
        if (!sessionActive || expectedGeneration != generation)
            throw new OperationCanceledException("敌人资源会话已结束。");
    }

    // 结束会话并归还敌人资源包引用
    internal void ReleaseSessionAssets() {
        if (!sessionActive && requestedBundles.Count == 0)
            return;

        // 更新会话编号，让仍在进行的旧操作失效
        sessionActive = false;
        generation++;

        // 归还资源包引用并清空会话缓存
        if (bundleManager != null) {
            foreach (string bundleName in requestedBundles)
                bundleManager.Release(bundleName);
        }

        requestedBundles.Clear();
        loadedAssetsTask = null;
        bundleManager = null;
    }
}
