// 在服务端启动时为场景中的出生点装配并生成敌人
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mirror;
using UnityEngine;

internal sealed class ServerEnemySpawner
{
    // 敌人根预制体所在的 Resources 目录
    const string EnemyRootPath = "Prefabs/";

    private readonly EnemyFactory factory;
    // 在途生成请求，停止后用于作废旧结果
    private readonly HashSet<object> pendingRequests = new HashSet<object>();
    private bool active;

    internal ServerEnemySpawner(EnemyFactory factory) {
        this.factory = factory;
    }

    // 为场景中所有出生点启动生成
    internal void SpawnAll() {
        active = true;
        EnemySpawnPoint[] points = UnityEngine.Object.FindObjectsByType<EnemySpawnPoint>(FindObjectsSortMode.None);
        for (int i = 0; i < points.Length; i++) {
            StartSpawn(points[i]);
        }
    }

    // 作废所有在途生成
    internal void CancelAll() {
        active = false;
        pendingRequests.Clear();
    }

    // 读取出生点的根预制体并启动一次生成
    private void StartSpawn(EnemySpawnPoint point) {
        // 根预制体与敌人 ID 同名，存放在 Resources/Prefabs 下
        string enemyId = point.EnemyId;
        GameObject rootPrefab = Resources.Load<GameObject>(EnemyRootPath + enemyId);
        if (rootPrefab == null) {
            Debug.LogError($"[ServerEnemySpawner] 找不到敌人根预制体：Resources/{EnemyRootPath}{enemyId}", point);
            return;
        }

        object request = new object();
        pendingRequests.Add(request);
        _ = SpawnAsync(enemyId, point.name, point.transform.position, point.transform.rotation, rootPrefab, request);
    }

    // 在出生点位姿实例化根对象，装配后交给网络生成
    private async Task SpawnAsync(string enemyId, string markerName, Vector3 position, Quaternion rotation,
        GameObject rootPrefab, object request) {
        GameObject enemy = null;
        try {
            enemy = UnityEngine.Object.Instantiate(rootPrefab, position, rotation);
            await factory.AssembleAsync(enemy, enemyId, () => IsCurrent(request));
            if (!IsCurrent(request))
                return;

            // 先写入同步 ID 再生成，客户端在生成消息里即可读到
            if (!enemy.TryGetComponent(out ClientEnemySpawner spawner))
                throw new InvalidOperationException("敌人根预制体缺少 ClientEnemySpawner。");
            spawner.SetEnemyIdOnServer(enemyId);
            NetworkServer.Spawn(enemy);

            enemy = null;
        } catch (Exception exception) {
            // 会话停止后不再记录或生成
            if (IsCurrent(request))
                Debug.LogError($"[ServerEnemySpawner] 出生点 {markerName} 生成敌人 {enemyId} 失败\n{exception}");
        } finally {
            // 未成功交给网络的临时对象需要销毁
            if (enemy != null)
                UnityEngine.Object.Destroy(enemy);
            pendingRequests.Remove(request);
        }
    }

    // 判断请求仍属于当前生效的生成批次
    private bool IsCurrent(object request) {
        return active && pendingRequests.Contains(request);
    }
}
