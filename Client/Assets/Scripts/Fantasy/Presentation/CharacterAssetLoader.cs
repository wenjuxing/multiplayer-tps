// 从 StreamingAssets/PC 的现有 AssetBundle 同步加载角色与敌人外观、武器和动画资源，并在清理时释放资源包。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FPSGame.Client
{
    // Fantasy 客户端专用的轻量资源加载器，不依赖旧客户端脚本中的资源管理实现。
    public sealed class CharacterAssetLoader : IDisposable
    {
        // 主包名，与 Tools > Build AssetBundles 的输出目录同名，用于读取 AssetBundleManifest。
        private const string MainBundleName = "PC";

        // 角色资源包名，包含 HeroCatalog 与 hero_01_prefab。
        private const string HeroBundleName = "heros";

        // 武器资源包名，包含 weapon_01_prefab。
        private const string WeaponBundleName = "weapons";

        // 角色动画包名，包含 Player.controller 与动画片段。
        private const string AnimationBundleName = "player_anim";

        // 敌人资源包名，包含 EnemyCatalog、enemy_01_prefab 与 enemy_01 动画控制器。
        private const string EnemyBundleName = "enemys";

        // 角色目录资源名。
        private const string HeroCatalogAssetName = "HeroCatalog";

        // 敌人目录资源名。
        private const string EnemyCatalogAssetName = "EnemyCatalog";

        // 共用武器预制体资源名。
        private const string WeaponPrefabAssetName = "weapon_01_prefab";

        // 角色动画控制器资源名。
        private const string AnimatorControllerAssetName = "Player";

        // 敌人动画控制器资源名。
        private const string EnemyControllerAssetName = "enemy_01";

        // 按加载顺序记录的资源包，释放时按相反顺序卸载。
        private readonly List<AssetBundle> loadedBundles = new List<AssetBundle>();

        // 记录已加载的资源包名，避免重复加载同一资源包。
        private readonly HashSet<string> loadedBundleNames = new HashSet<string>(StringComparer.Ordinal);

        // 主包对象，保存 AssetBundleManifest 并在最后卸载。
        private AssetBundle manifestBundle;

        // 是否已完成加载并持有有效资源。
        public bool IsLoaded { get; private set; }

        // 已加载的角色目录，提供角色键到外观预制体与 Avatar 的映射。
        public HeroCatalog Catalog { get; private set; }

        // 已加载的共用武器预制体。
        public GameObject WeaponPrefab { get; private set; }

        // 已加载的角色动画控制器。
        public RuntimeAnimatorController Controller { get; private set; }

        // 已加载的敌人目录，提供敌人类型键到外观预制体与 Avatar 的映射。
        public EnemyCatalog EnemyCatalog { get; private set; }

        // 已加载的敌人动画控制器。
        public RuntimeAnimatorController EnemyController { get; private set; }

        // 从 StreamingAssets/PC 同步加载主包清单以及角色与敌人相关资源包，失败时记录日志并释放已加载资源。
        public bool Load()
        {
            if (IsLoaded)
            {
                return true;
            }

            var rootPath = Path.Combine(Application.streamingAssetsPath, MainBundleName);
            try
            {
                // 先加载主包并读取清单，后续资源包及其依赖都按清单加载。
                var manifestPath = Path.Combine(rootPath, MainBundleName);
                manifestBundle = AssetBundle.LoadFromFile(manifestPath);
                if (manifestBundle == null)
                {
                    return FailLoad($"主包加载失败 path={manifestPath}");
                }

                var manifest = manifestBundle.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                if (manifest == null)
                {
                    return FailLoad($"主包缺少 AssetBundleManifest path={manifestPath}");
                }

                // 按角色与敌人外观需要加载动画、武器、角色与敌人资源包及其依赖。
                if (!LoadBundleWithDependencies(AnimationBundleName, rootPath, manifest, "Hero") ||
                    !LoadBundleWithDependencies(WeaponBundleName, rootPath, manifest, "Hero") ||
                    !LoadBundleWithDependencies(HeroBundleName, rootPath, manifest, "Hero"))
                {
                    return FailLoad("角色资源包加载失败");
                }

                // 敌人资源包缺失时记录 [Enemy] 错误。
                if (!LoadBundleWithDependencies(EnemyBundleName, rootPath, manifest, "Enemy"))
                {
                    return FailEnemyLoad("敌人资源包加载失败");
                }

                // 读取角色目录、武器预制体与动画控制器，任一缺失都按加载失败处理。
                Catalog = LoadAsset<HeroCatalog>(HeroBundleName, HeroCatalogAssetName, "Hero");
                WeaponPrefab = LoadAsset<GameObject>(WeaponBundleName, WeaponPrefabAssetName, "Hero");
                Controller = LoadAsset<RuntimeAnimatorController>(AnimationBundleName, AnimatorControllerAssetName, "Hero");
                if (Catalog == null || WeaponPrefab == null || Controller == null)
                {
                    return FailLoad("角色资源缺失，请确认已执行 Tools > Build AssetBundles");
                }

                // 读取敌人目录与动画控制器，任一缺失都记录 [Enemy] 错误并释放已加载资源。
                EnemyCatalog = LoadAsset<EnemyCatalog>(EnemyBundleName, EnemyCatalogAssetName, "Enemy");
                EnemyController = LoadAsset<RuntimeAnimatorController>(EnemyBundleName, EnemyControllerAssetName, "Enemy");
                if (EnemyCatalog == null || EnemyController == null)
                {
                    return FailEnemyLoad("敌人资源缺失，请确认已执行 Tools > Build AssetBundles");
                }

                IsLoaded = true;
                Debug.Log($"[Hero] assets loaded path={rootPath} bundles={loadedBundles.Count + 1}");
                return true;
            }
            catch (Exception exception)
            {
                return FailLoad($"加载异常 path={rootPath}: {exception.Message}");
            }
        }

        // 释放所有已加载资源包，调用前需先销毁所有角色实例。
        public void Dispose()
        {
            // 按加载的相反顺序卸载资源包，最后卸载主包。
            for (var index = loadedBundles.Count - 1; index >= 0; index--)
            {
                if (loadedBundles[index] != null)
                {
                    loadedBundles[index].Unload(false);
                }
            }

            loadedBundles.Clear();
            loadedBundleNames.Clear();

            if (manifestBundle != null)
            {
                manifestBundle.Unload(false);
                manifestBundle = null;
            }

            Catalog = null;
            WeaponPrefab = null;
            Controller = null;
            EnemyCatalog = null;
            EnemyController = null;
            IsLoaded = false;
        }

        // 加载指定资源包及其清单依赖，依赖加载顺序在目标包之前。
        private bool LoadBundleWithDependencies(string bundleName, string rootPath, AssetBundleManifest manifest, string category)
        {
            if (loadedBundleNames.Contains(bundleName))
            {
                return true;
            }

            // 清单返回全部递归依赖，逐个加载后再加载目标包。
            var dependencies = manifest.GetAllDependencies(bundleName);
            for (var index = 0; index < dependencies.Length; index++)
            {
                if (!LoadSingleBundle(dependencies[index], rootPath, category))
                {
                    return false;
                }
            }

            return LoadSingleBundle(bundleName, rootPath, category);
        }

        // 加载单个资源包并登记到已加载列表。
        private bool LoadSingleBundle(string bundleName, string rootPath, string category)
        {
            if (loadedBundleNames.Contains(bundleName))
            {
                return true;
            }

            var bundlePath = Path.Combine(rootPath, bundleName);
            var bundle = AssetBundle.LoadFromFile(bundlePath);
            if (bundle == null)
            {
                Debug.LogError($"[{category}] 资源包加载失败 path={bundlePath}，请先执行 Tools > Build AssetBundles");
                return false;
            }

            loadedBundleNames.Add(bundleName);
            loadedBundles.Add(bundle);
            return true;
        }

        // 从指定资源包读取资源并检查结果，资源缺失时输出带包名与资源名的错误日志。
        private T LoadAsset<T>(string bundleName, string assetName, string category) where T : UnityEngine.Object
        {
            AssetBundle targetBundle = null;
            for (var index = 0; index < loadedBundles.Count; index++)
            {
                if (string.Equals(loadedBundles[index].name, bundleName, StringComparison.Ordinal))
                {
                    targetBundle = loadedBundles[index];
                    break;
                }
            }

            if (targetBundle == null)
            {
                Debug.LogError($"[{category}] 资源包未加载 bundle={bundleName} asset={assetName}");
                return null;
            }

            var asset = targetBundle.LoadAsset<T>(assetName);
            if (asset == null)
            {
                Debug.LogError($"[{category}] 资源缺失 bundle={bundleName} asset={assetName}");
            }

            return asset;
        }

        // 记录加载失败日志、释放已打开的资源包并返回失败结果。
        private bool FailLoad(string message)
        {
            Debug.LogError($"[Hero] 加载角色资源失败: {message}，请先执行 Tools > Build AssetBundles");
            Dispose();
            return false;
        }

        // 记录敌人资源加载失败日志并释放已打开的资源包。
        private bool FailEnemyLoad(string message)
        {
            Debug.LogError($"[Enemy] 加载敌人资源失败: {message}，请先执行 Tools > Build AssetBundles");
            Dispose();
            return false;
        }
    }
}
