// 优先级选择器，按顺序执行子节点，任一成功则成功，全部失败才失败
using System.Collections.Generic;

public class Selector : BTNode {
    // 保存子节点列表
    protected readonly List<BTNode> children = new List<BTNode>();
    // 当前正在执行的子节点索引
    private int currentChildIndex = 0;

    // 构造空选择器节点
    public Selector() { }

    // 使用传入子节点列表初始化选择器
    public Selector(params BTNode[] nodes) {
        if (nodes != null) {
            children.AddRange(nodes);
        }
    }

    // 添加子节点
    public Selector AddChild(BTNode node) {
        if (node != null) {
            children.Add(node);
        }
        return this;
    }

    // 进入选择器时重置子节点索引
    public override void OnEnter(Blackboard blackboard) {
        currentChildIndex = 0;
    }

    // 依次评估子节点直至找到成功的节点
    public override NodeState OnUpdate(Blackboard blackboard) {
        // 无子节点时视为失败
        if (children.Count == 0) {
            return NodeState.Failure;
        }

        // 尝试各个子节点
        while (currentChildIndex < children.Count) {
            BTNode child = children[currentChildIndex];
            NodeState childState = child.Tick(blackboard);

            // 子节点仍在运行，保持整体 Running
            if (childState == NodeState.Running) {
                return NodeState.Running;
            }

            // 任一子节点成功，整体立即成功
            if (childState == NodeState.Success) {
                return NodeState.Success;
            }

            // 当前子节点失败，尝试下一个候选
            currentChildIndex++;
        }

        // 所有子节点均失败
        return NodeState.Failure;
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
