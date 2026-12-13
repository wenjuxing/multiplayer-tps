// 在服务端管理敌人生命值并在网络各端同步状态与死亡事件
using System;
using Mirror;
using UnityEngine;

public class EnemyHealth : NetworkBehaviour {
    // 敌人最大生命值
    [SerializeField] private int maxHealth = 100;
    // 服务端权威同步的当前生命值
    [SyncVar(hook = nameof(OnHealthChanged))] private int health;

    public int MaxHealth => maxHealth;
    public int Health => health;
    // 判断当前敌人是否已阵亡
    public bool IsDead => health <= 0;

    // 生命值发生变化时通知订阅者
    public event Action<int, int> HealthChanged;
    // 敌人阵亡时通知订阅者
    public event Action Death;

    // 服务端初始化生命值
    public override void OnStartServer() {
        health = maxHealth;
    }

    // 在服务端结算受击伤害
    public void ServerTakeDamage(int amount, uint attackerNetId) {
        // 仅限服务端结算，且已死亡或无效数值时不处理
        if (!isServer || amount <= 0 || IsDead) {
            return;
        }

        // 扣除生命值并限制下限为零
        int oldHealth = health;
        health = Math.Max(0, health - amount);
        Debug.Log($"[EnemyHealth] Enemy netId={netId} 受击 {amount}，剩余 {health}（来自 netId={attackerNetId}）");

        // 生命耗尽时触发死亡事件
        if (health == 0 && oldHealth > 0) {
            Death?.Invoke();
            EventCenter.Publish(new EnemyDiedEvent(netId, GetEnemyId()));
            RpcOnDeath();
        }
    }

    // 广播死亡表现到客户端
    [ClientRpc]
    private void RpcOnDeath() {
        if (!isServer) {
            Death?.Invoke();
            EventCenter.Publish(new EnemyDiedEvent(netId, GetEnemyId()));
        }
    }

    // 读取由 ClientEnemySpawner 同步的敌人目录 ID
    private string GetEnemyId() {
        return TryGetComponent(out ClientEnemySpawner spawner) ? spawner.EnemyId : string.Empty;
    }

    // 响应网络变量同步钩子
    private void OnHealthChanged(int oldValue, int newValue) {
        HealthChanged?.Invoke(oldValue, newValue);
    }
}
