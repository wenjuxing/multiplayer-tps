// 实现敌人的近战挥击与伤害结算逻辑
using System;
using UnityEngine;

[Serializable]
public class MeleeAttackBehaviour : IAttackBehaviour {
    // 近战攻击有效范围
    [SerializeField] private float attackRange = 2f;
    // 攻击冷却时间
    [SerializeField] private float attackCooldown = 1.5f;
    // 近战伤害数值
    [SerializeField] private int damage = 20;

    // 下次允许攻击的时间戳
    private float nextAttackTime = 0f;

    public float AttackRange => attackRange;
    public float AttackCooldown => attackCooldown;
    public int Damage => damage;

    // 构造默认参数的近战策略
    public MeleeAttackBehaviour(float attackRange = 2f, float attackCooldown = 1.5f, int damage = 20) {
        this.attackRange = attackRange;
        this.attackCooldown = attackCooldown;
        this.damage = damage;
    }

    // 检查冷却状态和目标距离
    public bool CanAttack(Transform attacker, Transform target) {
        // 目标失效或冷却未就绪时不可攻击
        if (attacker == null || target == null || Time.time < nextAttackTime) {
            return false;
        }

        // 目标处于攻击射程内
        float sqrDistance = (target.position - attacker.position).sqrMagnitude;
        return sqrDistance <= attackRange * attackRange;
    }

    // 结算伤害并刷新冷却时间
    public void ExecuteAttack(Transform attacker, Transform target, uint attackerNetId) {
        if (!CanAttack(attacker, target)) {
            return;
        }

        // 更新下次攻击时间
        nextAttackTime = Time.time + attackCooldown;

        // 尝试对玩家生命组件造成伤害
        PlayerHealth playerHealth = target.GetComponentInParent<PlayerHealth>();
        if (playerHealth != null) {
            playerHealth.ServerTakeDemage(damage, attackerNetId);
            Debug.Log($"[EnemyCombat] 攻击玩家成功，造成 {damage} 点伤害");
        }
    }
}
