// 在出生点附近随机采样可达位置并巡逻停留的动作节点
using UnityEngine;
using UnityEngine.AI;

public class RandomPatrolAction : BTNode {
    // 巡逻半径与到达后的等待时间
    private readonly float patrolRadius;
    private readonly float idleWaitTime;

    // 记录当次寻路与等待状态
    private bool hasDestination = false;
    private bool isWaiting = false;
    private float waitEndTime = 0f;

    // 构造带参数的巡逻动作节点
    public RandomPatrolAction(float patrolRadius = 10f, float idleWaitTime = 2.5f) {
        this.patrolRadius = patrolRadius;
        this.idleWaitTime = idleWaitTime;
    }

    // 进入节点时重置临时状态
    public override void OnEnter(Blackboard blackboard) {
        hasDestination = false;
        isWaiting = false;
        waitEndTime = 0f;
    }

    // 驱动巡逻点采样与移动等待逻辑
    public override NodeState OnUpdate(Blackboard blackboard) {
        // 校验寻路代理有效性
        if (!blackboard.TryGet("Agent", out NavMeshAgent agent) || agent == null || !agent.isOnNavMesh) {
            return NodeState.Failure;
        }

        Vector3 spawnPoint = blackboard.Get<Vector3>("SpawnPoint", agent.transform.position);

        // 如果到达后处于观察等待状态（基于绝对时间戳，不受 Tick 频率影响）
        if (isWaiting) {
            if (Time.time >= waitEndTime) {
                // 等待结束，重新开始下一次采样
                isWaiting = false;
                hasDestination = false;
                waitEndTime = 0f;
                return NodeState.Success;
            }
            return NodeState.Running;
        }

        // 如果尚未分配目标巡逻点，在出生点周围随机采样
        if (!hasDestination) {
            if (TrySampleRandomPoint(spawnPoint, patrolRadius, out Vector3 destination)) {
                agent.isStopped = false;
                agent.SetDestination(destination);
                hasDestination = true;
            } else {
                return NodeState.Failure;
            }
        }

        // 检查是否已经接近目标点
        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.2f) {
            isWaiting = true;
            waitEndTime = Time.time + idleWaitTime;
            agent.isStopped = true;
        }

        return NodeState.Running;
    }

    // 在指定中心和半径内采样可通行的 NavMesh 坐标
    private bool TrySampleRandomPoint(Vector3 center, float radius, out Vector3 result) {
        Vector2 randomCircle = Random.insideUnitCircle * radius;
        Vector3 randomPos = center + new Vector3(randomCircle.x, 0f, randomCircle.y);

        if (NavMesh.SamplePosition(randomPos, out NavMeshHit hit, radius, NavMesh.AllAreas)) {
            result = hit.position;
            return true;
        }

        result = center;
        return false;
    }

    // 退出巡逻动作时清理状态
    public override void OnExit(Blackboard blackboard) {
        hasDestination = false;
        isWaiting = false;
        waitEndTime = 0f;
    }
}
