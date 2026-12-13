// 行为树所有节点的抽象基类
public abstract class BTNode {
    // 记录节点当前状态
    public NodeState State { get; protected set; } = NodeState.Failure;

    // 进入节点时执行初始化
    public virtual void OnEnter(Blackboard blackboard) { }

    // 驱动当前节点执行并返回运行状态
    public abstract NodeState OnUpdate(Blackboard blackboard);

    // 退出节点时执行清理
    public virtual void OnExit(Blackboard blackboard) { }

    // 调度节点生命周期，自动管理进入、更新与退出
    public NodeState Tick(Blackboard blackboard) {
        // 节点之前未处于运行状态时先调用进入
        if (State != NodeState.Running) {
            OnEnter(blackboard);
        }

        // 驱动当帧逻辑
        State = OnUpdate(blackboard);

        // 如果节点当帧完成，则执行退出清理
        if (State != NodeState.Running) {
            OnExit(blackboard);
        }

        return State;
    }

    // 重置节点状态
    public virtual void Reset() {
        State = NodeState.Failure;
    }
}
