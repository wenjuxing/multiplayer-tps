// 近战敌人控制器，由基类提供通用 AI 行为，本类只提供近战攻击策略
using UnityEngine;

public class MeleeEnemyAI : EnemyAIBase {
    // 近战攻击配置
    [Header("Combat Settings")]
    [SerializeField] private MeleeAttackBehaviour meleeAttack = new MeleeAttackBehaviour(2f, 1.5f, 20);

    // 向基类提供近战攻击策略
    protected override IAttackBehaviour AttackBehaviour => meleeAttack;
}
