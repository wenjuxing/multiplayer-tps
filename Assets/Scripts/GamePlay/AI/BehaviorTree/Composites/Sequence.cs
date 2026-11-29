// 顺序执行所有子节点，任一失败则失败，全部成功才成功
using System.Collections.Generic;

public class Sequence : BTNode {
    // 保存子节点列表
    protected readonly List<BTNode> children = new List<BTNode>();
    // 当前正在执行的子节点索引
    private int currentChildIndex = 0;

    // 构造空顺序节点
    public Sequence() { }

    // 使用传入子节点列表初始化顺序节点
    public Sequence(params BTNode[] nodes) {
        if (nodes != null) {
            children.AddRange(nodes);
        }
    }

    // 添加子节点
    public Sequence AddChild(BTNode node) {
        if (node != null) {
            children.Add(node);
        }
        return this;
    }

    // 进入顺序节点时重置子节点索引
    public override void OnEnter(Blackboard blackboard) {
        currentChildIndex = 0;
    }

    // 依次评估子节点
    public override NodeState OnUpdate(Blackboard blackboard) {
        // 无子节点时视为成功
        if (children.Count == 0) {
            return NodeState.Success;
        }

        // 从当前未完成的子节点继续执行
        while (currentChildIndex < children.Count) {
            BTNode child = children[currentChildIndex];
            NodeState childState = child.Tick(blackboard);

            // 子节点仍在运行，保持整体 Running
            if (childState == NodeState.Running) {
                return NodeState.Running;
            }

            // 任一子节点失败，整体立即失败
            if (childState == NodeState.Failure) {
                return NodeState.Failure;
            }

            // 当前子节点成功，推进到下一个
            currentChildIndex++;
        }

        // 所有子节点均成功
        return NodeState.Success;
    }

    // 退出时重置子节点状态
    public override void OnExit(Blackboard blackboard) {
        currentChildIndex = 0;
        for (int i = 0; i < children.Count; i++) {
            children[i].Reset();
        }
    }

    // 重置所有子节点
    public override void Reset() {
        base.Reset();
        currentChildIndex = 0;
        for (int i = 0; i < children.Count; i++) {
            children[i].Reset();
        }
    }
}
