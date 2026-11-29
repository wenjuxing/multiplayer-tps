// 定义攻击行为策略的通用接口
using UnityEngine;

public interface IAttackBehaviour {
    // 攻击有效距离
    float AttackRange { get; }
    // 攻击冷却时间（秒）
    float AttackCooldown { get; }

    // 检查是否满足攻击条件
    bool CanAttack(Transform attacker, Transform target);

    // 执行单次攻击逻辑
    void ExecuteAttack(Transform attacker, Transform target, uint attackerNetId);
}
