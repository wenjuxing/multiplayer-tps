// 在服务端按固定间隔为出生点装配并生成敌人
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mirror;
using UnityEngine;

internal sealed class ServerEnemySpawner
{
    // 敌人根预制体所在的 Resources 目录
    const string EnemyRootPath = "Prefabs/";
    // 周期生成的时间间隔（秒）
    const float SpawnInterval = 5f;
    // 同时存活的敌人数量上限
    const int MaxAliveEnemies = 5;

    private readonly EnemyFactory factory;
    // 在途生成请求，停止后用于作废旧结果
    private readonly HashSet<object> pendingRequests = new HashSet<object>();
    private bool active;
    // 周期生成使用的出生点，开局时确定
    private EnemySpawnPoint spawnPoint;
    // 出生点的根预制体，开局加载一次供后续生成复用
    private GameObject rootPrefab;
    // 当前存活的敌人数量，成功生成时加一、收到死亡事件时减一
    private int aliveEnemies;
    // 距离下一次生成的累计时间
    private float spawnTimer;

    internal ServerEnemySpawner(EnemyFactory factory) {
        this.factory = factory;
    }

    // 在服务端启动时确定出生点并立即生成第一个敌人
    internal void StartSpawning() {
        active = true;
        spawnTimer = 0f;
        aliveEnemies = 0;
        // 订阅敌人死亡事件维护存活计数，避免周期扫描场景
        EventCenter.Subscribe<EnemyDiedEvent>(OnEnemyDied);

        // 周期生成只使用场景中的第一个出生点
        EnemySpawnPoint[] points = UnityEngine.Object.FindObjectsByType<EnemySpawnPoint>(FindObjectsSortMode.None);
        if (points.Length == 0) {
            Debug.LogError("[ServerEnemySpawner] 场景中缺少 EnemySpawnPoint，无法生成敌人。");
            CancelAll();
            return;
        }
        if (points.Length > 1)
            Debug.LogWarning($"[ServerEnemySpawner] 场景中存在 {points.Length} 个出生点，当前只使用 {points[0].name}。");

        spawnPoint = points[0];

        // 根预制体与敌人 ID 同名，存放在 Resources/Prefabs 下；加载失败时不再补充
        string enemyId = spawnPoint.EnemyId;
        rootPrefab = Resources.Load<GameObject>(EnemyRootPath + enemyId);
        if (rootPrefab == null) {
            Debug.LogError($"[ServerEnemySpawner] 找不到敌人根预制体：Resources/{EnemyRootPath}{enemyId}", spawnPoint);
            CancelAll();
            return;
        }

        StartSpawn();
    }

    // 按固定间隔补充敌人，由服务端每帧驱动
    internal void Tick(float deltaTime) {
        // 未开始或没有可用出生点时不做处理
        if (!active || spawnPoint == null)
            return;

        spawnTimer += deltaTime;
        if (spawnTimer < SpawnInterval)
            return;

        // 到点后重置计时，卡顿后丢弃多余积累
        spawnTimer = 0f;

        // 存活数达到上限时跳过本次生成，等敌人阵亡后再补充
        if (aliveEnemies >= MaxAliveEnemies)
            return;

        StartSpawn();
    }

    // 作废所有在途生成并停止周期补充
    internal void CancelAll() {
        active = false;
        pendingRequests.Clear();
        spawnPoint = null;
        rootPrefab = null;
        spawnTimer = 0f;
        aliveEnemies = 0;
        EventCenter.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
    }

    // 在出生点位姿启动一次生成
    private void StartSpawn() {
        object request = new object();
        pendingRequests.Add(request);
        _ = SpawnAsync(spawnPoint.EnemyId, spawnPoint.name, spawnPoint.transform.position,
            spawnPoint.transform.rotation, rootPrefab, request);
    }

    // 在出生点位姿实例化根对象，装配后交给网络生成
    private async Task SpawnAsync(string enemyId, string markerName, Vector3 position, Quaternion rotation,
        GameObject prefab, object request) {
        GameObject enemy = null;
        try {
            enemy = UnityEngine.Object.Instantiate(prefab, position, rotation);
            await factory.AssembleAsync(enemy, enemyId, () => IsCurrent(request));
            if (!IsCurrent(request))
                return;

            // 先写入同步 ID 再生成，客户端在生成消息里即可读到
            if (!enemy.TryGetComponent(out ClientEnemySpawner spawner))
                throw new InvalidOperationException("敌人根预制体缺少 ClientEnemySpawner。");
            spawner.SetEnemyIdOnServer(enemyId);
            NetworkServer.Spawn(enemy);
            // 生成成功后计入存活数，死亡事件到达时再减一
            aliveEnemies++;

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

    // 敌人死亡后减少存活计数
    private void OnEnemyDied(EnemyDiedEvent evt) {
        // Host 上客户端视图不会重复发布，此处只处理一次服务端通知
        if (aliveEnemies > 0)
            aliveEnemies--;
    }
}
