// 保存敌人外观配置并按敌人 ID 查找
using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class EnemyDefinition
{
    // 用于查找和网络同步的敌人 ID
    [SerializeField] string enemyId;
    // 敌人视觉预制体，不含网络组件与动画控制器
    [SerializeField] GameObject visualPrefab;
    // 视觉模型使用的骨骼映射
    [SerializeField] Avatar avatar;

    public string EnemyId => enemyId;
    public GameObject VisualPrefab => visualPrefab;
    public Avatar Avatar => avatar;
}

[CreateAssetMenu(menuName = "FPSGame/Enemy Catalog", fileName = "EnemyCatalog")]
public sealed class EnemyCatalog : ScriptableObject
{
    // 可供运行时装配的敌人外观配置
    [SerializeField] List<EnemyDefinition> enemies = new List<EnemyDefinition>();

    // 按敌人 ID 查找对应配置
    public bool TryGetEnemy(string enemyId, out EnemyDefinition definition) {
        definition = null;
        if (string.IsNullOrWhiteSpace(enemyId)) {
            return false;
        }

        // 按目录顺序返回第一个精确匹配的敌人
        foreach (EnemyDefinition candidate in enemies) {
            if (candidate != null && string.Equals(candidate.EnemyId, enemyId, StringComparison.Ordinal)) {
                definition = candidate;
                return true;
            }
        }

        return false;
    }
}
