// 驱动导航代理逼近目标的追击动作节点
using UnityEngine;
using UnityEngine.AI;

public class ChaseTargetAction : BTNode {
    // 上次刷新寻路终点的时间戳
    private float lastRepathTime = 0f;
    // 刷新寻路终点的间隔（秒）
    private const float RepathInterval = 0.2f;

    // 驱动代理实时追赶目标
    public override NodeState OnUpdate(Blackboard blackboard) {
        // 校验目标与导航代理
        if (!blackboard.TryGet("Target", out Transform target) || target == null ||
            !blackboard.TryGet("Agent", out NavMeshAgent agent) || agent == null || !agent.isOnNavMesh) {
            return NodeState.Failure;
        }

        // 确保代理处于移动状态
        if (agent.isStopped) {
            agent.isStopped = false;
        }

        // 定期重新计算目标路径，减少每帧计算开销
        if (Time.time >= lastRepathTime + RepathInterval) {
            lastRepathTime = Time.time;
            agent.SetDestination(target.position);
        }

        return NodeState.Running;
    }
}
