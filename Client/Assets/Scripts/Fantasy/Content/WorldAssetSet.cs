// 持有单局游戏需要的 YooAsset 资源句柄和类型化表现资源。
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using YooAsset;

namespace FPSGame.Client
{
    // 单局资源集合，全部对象销毁后统一释放八个显式入口的句柄。
    public sealed class WorldAssetSet : IDisposable
    {
        // 八个资源入口按固定顺序保存，释放时逐个处理。
        private readonly List<AssetHandle> handles = new List<AssetHandle>(8);

        // 角色目录资源句柄。
        private AssetHandle heroCatalogHandle;

        // 敌人目录资源句柄。
        private AssetHandle enemyCatalogHandle;

        // 武器预制体资源句柄。
        private AssetHandle weaponPrefabHandle;

        // 玩家动画控制器资源句柄。
        private AssetHandle playerControllerHandle;

        // 敌人动画控制器资源句柄。
        private AssetHandle enemyControllerHandle;

        // 准星精灵资源句柄。
        private AssetHandle crosshairSpriteHandle;

        // 开火特效模板资源句柄。
        private AssetHandle shotEffectPrefabHandle;

        // 基础材质资源句柄。
        private AssetHandle capsuleBaseMaterialHandle;

        // 是否已完成全部资源加载。
        public bool IsLoaded { get; private set; }

        // 角色目录资源。
        public HeroCatalog HeroCatalog { get; private set; }

        // 敌人目录资源。
        public EnemyCatalog EnemyCatalog { get; private set; }

        // 共用武器预制体。
        public GameObject WeaponPrefab { get; private set; }

        // 玩家动画控制器。
        public RuntimeAnimatorController PlayerController { get; private set; }

        // 敌人动画控制器。
        public RuntimeAnimatorController EnemyController { get; private set; }

        // 准星精灵。
        public Sprite CrosshairSprite { get; private set; }

        // 开火特效预制体模板。
        public GameObject ShotEffectPrefab { get; private set; }

        // 命中特效运行时材质使用的基础模板。
        public Material CapsuleBaseMaterial { get; private set; }

        // 并行启动八个资源请求并等待全部完成，任一资源失败时释放全部句柄。
        public async Task<bool> LoadAsync(ResourcePackage package)
        {
            if (IsLoaded)
            {
                return true;
            }

            if (package == null)
            {
                Debug.LogError("[Resource] 单局资源加载失败：资源包尚未初始化");
                return false;
            }

            try
            {
                StartLoads(package);
                await WaitForLoadsAsync();

                if (!TryReadResources())
                {
                    Dispose();
                    return false;
                }

                IsLoaded = true;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError($"[Resource] 单局资源加载异常: {exception}");
                Dispose();
                return false;
            }
        }

        // 释放全部资源句柄并清空表现资源引用。
        public void Dispose()
        {
            for (int index = 0; index < handles.Count; index++)
            {
                AssetHandle handle = handles[index];
                if (handle != null)
                {
                    handle.Release();
                }
            }

            handles.Clear();
            heroCatalogHandle = null;
            enemyCatalogHandle = null;
            weaponPrefabHandle = null;
            playerControllerHandle = null;
            enemyControllerHandle = null;
            crosshairSpriteHandle = null;
            shotEffectPrefabHandle = null;
            capsuleBaseMaterialHandle = null;

            HeroCatalog = null;
            EnemyCatalog = null;
            WeaponPrefab = null;
            PlayerController = null;
            EnemyController = null;
            CrosshairSprite = null;
            ShotEffectPrefab = null;
            CapsuleBaseMaterial = null;
            IsLoaded = false;
        }

        // 启动八个显式地址的异步加载并统一登记句柄供释放。
        private void StartLoads(ResourcePackage package)
        {
            heroCatalogHandle = RegisterHandle(
                package.LoadAssetAsync<HeroCatalog>(GameAssetAddresses.HeroCatalog));
            enemyCatalogHandle = RegisterHandle(
                package.LoadAssetAsync<EnemyCatalog>(GameAssetAddresses.EnemyCatalog));
            weaponPrefabHandle = RegisterHandle(
                package.LoadAssetAsync<GameObject>(GameAssetAddresses.Weapon01Prefab));
            playerControllerHandle = RegisterHandle(
                package.LoadAssetAsync<RuntimeAnimatorController>(GameAssetAddresses.PlayerController));
            enemyControllerHandle = RegisterHandle(
                package.LoadAssetAsync<RuntimeAnimatorController>(GameAssetAddresses.EnemyController));
            crosshairSpriteHandle = RegisterHandle(
                package.LoadAssetAsync<Sprite>(GameAssetAddresses.CrosshairSprite));
            shotEffectPrefabHandle = RegisterHandle(
                package.LoadAssetAsync<GameObject>(GameAssetAddresses.ShotEffectPrefab));
            capsuleBaseMaterialHandle = RegisterHandle(
                package.LoadAssetAsync<Material>(GameAssetAddresses.CapsuleBaseMaterial));
        }

        // 把新创建的资源句柄加入统一释放列表。
        private AssetHandle RegisterHandle(AssetHandle handle)
        {
            handles.Add(handle);
            return handle;
        }

        // 依次等待八个加载操作完成，保证失败清理时没有仍在运行的句柄。
        private async Task WaitForLoadsAsync()
        {
            await heroCatalogHandle;
            await enemyCatalogHandle;
            await weaponPrefabHandle;
            await playerControllerHandle;
            await enemyControllerHandle;
            await crosshairSpriteHandle;
            await shotEffectPrefabHandle;
            await capsuleBaseMaterialHandle;
        }

        // 从完成的句柄中读取八个类型化资源，任一失败时记录对应领域错误。
        private bool TryReadResources()
        {
            if (!TryGetAsset(heroCatalogHandle, GameAssetAddresses.HeroCatalog, "Hero",
                    out HeroCatalog heroCatalog))
            {
                return false;
            }

            if (!TryGetAsset(enemyCatalogHandle, GameAssetAddresses.EnemyCatalog, "Enemy",
                    out EnemyCatalog enemyCatalog))
            {
                return false;
            }

            if (!TryGetAsset(weaponPrefabHandle, GameAssetAddresses.Weapon01Prefab, "Hero",
                    out GameObject weaponPrefab))
            {
                return false;
            }

            if (!TryGetAsset(playerControllerHandle, GameAssetAddresses.PlayerController, "Hero",
                    out RuntimeAnimatorController playerController))
            {
                return false;
            }

            if (!TryGetAsset(enemyControllerHandle, GameAssetAddresses.EnemyController, "Enemy",
                    out RuntimeAnimatorController enemyController))
            {
                return false;
            }

            if (!TryGetAsset(crosshairSpriteHandle, GameAssetAddresses.CrosshairSprite, "UI",
                    out Sprite crosshairSprite))
            {
                return false;
            }

            if (!TryGetAsset(shotEffectPrefabHandle, GameAssetAddresses.ShotEffectPrefab, "Combat",
                    out GameObject shotEffectPrefab))
            {
                return false;
            }

            if (!TryGetAsset(capsuleBaseMaterialHandle, GameAssetAddresses.CapsuleBaseMaterial, "Combat",
                    out Material capsuleBaseMaterial))
            {
                return false;
            }

            HeroCatalog = heroCatalog;
            EnemyCatalog = enemyCatalog;
            WeaponPrefab = weaponPrefab;
            PlayerController = playerController;
            EnemyController = enemyController;
            CrosshairSprite = crosshairSprite;
            ShotEffectPrefab = shotEffectPrefab;
            CapsuleBaseMaterial = capsuleBaseMaterial;
            return true;
        }

        // 校验句柄加载状态并转换为指定类型，失败时写出包含地址的错误日志。
        private static bool TryGetAsset<TAsset>(AssetHandle handle, string address, string category,
            out TAsset asset) where TAsset : UnityEngine.Object
        {
            asset = null;
            if (handle == null)
            {
                Debug.LogError($"[{category}] 资源句柄为空 address={address}");
                return false;
            }

            if (handle.Status != EOperationStatus.Succeeded)
            {
                Debug.LogError($"[{category}] 资源加载失败 address={address} error={handle.Error}");
                return false;
            }

            asset = handle.GetAssetObject<TAsset>();
            if (asset == null)
            {
                Debug.LogError($"[{category}] 资源类型不匹配或缺失 address={address}");
                return false;
            }

            return true;
        }
    }
}
