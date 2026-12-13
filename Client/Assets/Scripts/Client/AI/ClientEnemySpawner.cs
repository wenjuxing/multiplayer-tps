// 同步网络敌人的 ID 并在客户端生成对应敌人
using System;
using System.Threading.Tasks;
using Mirror;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ClientEnemySpawner : NetworkBehaviour
{
    // 服务端同步的敌人 ID
    [SyncVar(hook = nameof(OnEnemyIdChanged))]
    private string enemyId;

    // 已完成本地生成的敌人 ID
    private string spawnedEnemyId;
    // 在途生成请求，用于拦截过期结果
    private object activeRequest;
    // 在途生成的敌人 ID，与请求标记一起清空
    private string pendingEnemyId;

    public string EnemyId => enemyId;

    // 在服务端设置并同步敌人 ID
    public void SetEnemyIdOnServer(string value) {
        // 检查服务端状态和敌人 ID
        if (!NetworkServer.active)
            throw new InvalidOperationException("敌人 ID 只能由服务端设置。");
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("enemyId 不能为空。", nameof(value));

        enemyId = value;
    }

    // 为纯客户端启动初次生成
    public override void OnStartClient() {
        base.OnStartClient();
        if (isServer)
            return;

        StartClientSpawn(enemyId);
    }

    // 收到新敌人 ID 时重新生成客户端敌人
    void OnEnemyIdChanged(string oldValue, string newValue) {
        if (isClient && !isServer)
            StartClientSpawn(newValue);
    }

    // 停止客户端时让在途生成失效
    public override void OnStopClient() {
        Cancel();
        base.OnStopClient();
    }

    // 按敌人 ID 启动一次客户端生成
    private void StartClientSpawn(string value) {
        // 空敌人 ID 无法生成
        if (string.IsNullOrWhiteSpace(value)) {
            Debug.LogError("[ClientEnemySpawner] 服务端同步的敌人 ID 为空。", this);
            return;
        }

        // 已生成或同一 ID 正在生成时忽略重复请求
        if (string.Equals(spawnedEnemyId, value, StringComparison.Ordinal) ||
            string.Equals(pendingEnemyId, value, StringComparison.Ordinal))
            return;

        object request = new object();
        activeRequest = request;
        pendingEnemyId = value;
        _ = SpawnAsync(value, request);
    }

    // 调用工厂装配敌人，并只为当前请求提交结果
    private async Task SpawnAsync(string value, object request) {
        try {
            // 客户端与网络管理器共用同一个敌人装配会话
            CharacterNetworkManager manager = NetworkManager.singleton as CharacterNetworkManager;
            if (manager == null || manager.EnemyFactory == null)
                throw new InvalidOperationException("场景中没有可用的角色网络管理器。");

            await manager.EnemyFactory.AssembleAsync(gameObject, value, () => IsCurrent(value, request));
            if (IsCurrent(value, request))
                spawnedEnemyId = value;
        } catch (Exception exception) {
            // 客户端生成失败只记录错误，不断开连接
            if (IsCurrent(value, request))
                Debug.LogError($"[ClientEnemySpawner] 客户端生成敌人 {value} 失败\n{exception}", this);
        } finally {
            // 旧请求结束时保留较新的请求标记
            if (activeRequest == request)
                Cancel();
        }
    }

    // 判断请求仍属于存活的敌人实例及当前同步 ID
    private bool IsCurrent(string value, object request) {
        return this != null && activeRequest == request && isClient && !isServer &&
            NetworkClient.active && string.Equals(enemyId, value, StringComparison.Ordinal);
    }

    // 取消当前请求
    private void Cancel() {
        activeRequest = null;
        pendingEnemyId = null;
    }
}
