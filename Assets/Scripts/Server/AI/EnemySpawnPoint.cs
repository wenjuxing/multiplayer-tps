// 标记服务端启动时需要生成的敌人
using UnityEngine;

public sealed class EnemySpawnPoint : MonoBehaviour
{
    // 该出生点生成的敌人 ID，同时决定根预制体名称
    [SerializeField] private string enemyId = "enemy_01";

    public string EnemyId => enemyId;
}
