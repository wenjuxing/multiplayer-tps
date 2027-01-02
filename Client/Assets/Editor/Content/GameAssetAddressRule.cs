// 为 GameAssets 资源包中的直接加载入口分配固定业务地址。
using System;
using System.Collections.Generic;
using FPSGame.Client;
using YooAsset.Editor;

// 只为八个入口资源返回地址，其余资源保持无业务地址并按依赖加载。
[DisplayName("定位地址: GameAssets 显式入口")]
public sealed class GameAssetAddressRule : IAddressRule
{
    // 资源路径到业务地址的固定映射，路径变化时由资源构建校验直接失败。
    private static readonly Dictionary<string, string> AddressByAssetPath =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Assets/GameAssets/Heros/HeroCatalog.asset", GameAssetAddresses.HeroCatalog },
            { "Assets/GameAssets/Enemys/EnemyCatalog.asset", GameAssetAddresses.EnemyCatalog },
            { "Assets/GameAssets/Weapons/weapon_01/weapon_01_prefab.prefab", GameAssetAddresses.Weapon01Prefab },
            { "Assets/GameAssets/Animations/PlayerAnims/Player.controller", GameAssetAddresses.PlayerController },
            { "Assets/GameAssets/Animations/EnemyAnims/enemy_01/enemy_01.controller", GameAssetAddresses.EnemyController },
            { "Assets/GameAssets/UI/crosshair-022.png", GameAssetAddresses.CrosshairSprite },
            { "Assets/GameAssets/VFX/ShotEffect.prefab", GameAssetAddresses.ShotEffectPrefab },
            { "Assets/GameAssets/Materials/CapsuleBase.mat", GameAssetAddresses.CapsuleBaseMaterial }
        };

    // 暴露只读的预期地址映射，供资源构建前校验配置和资源路径。
    public static IReadOnlyDictionary<string, string> ExpectedAddresses => AddressByAssetPath;

    // 返回入口资源的显式地址，其他资源返回空字符串以禁用业务寻址。
    string IAddressRule.GetAssetAddress(AddressRuleData data)
    {
        string address;
        if (AddressByAssetPath.TryGetValue(data.AssetPath, out address))
        {
            return address;
        }

        return string.Empty;
    }
}
