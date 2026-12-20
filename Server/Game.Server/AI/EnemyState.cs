// 保存单个敌人在服务端权威模拟中的状态与 AI 运行数据。
using System.Collections.Generic;
using FPSGame.Shared.AI;
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.AI
{
    // 服务端维护的敌人状态，供 AI 更新、命中结算、快照广播与事件通知使用。
    public sealed class EnemyState
    {
        // 服务端分配的敌人编号。
        public long EnemyId;

        // 敌人使用的共享数值配置。
        public EnemyConfig Config = EnemyConfig.Default;

        // 敌人胶囊中心的世界位置。
        public Vec3 Position;

        // 水平朝向弧度，0 朝向 +Z。
        public float Yaw;

        // 当前血量。
        public float Health;

        // 当前 AI 状态，写入快照的 State 字段。
        public EnemyStateType State = EnemyStateType.Idle;

        // 当前追击的目标玩家编号，0 表示没有目标。
        public long TargetPlayerId;

        // 刷新点对应的胶囊中心位置，也是巡逻路径点的中心。
        public Vec3 SpawnCenter;

        // 待机巡逻使用的路径点列表，按顺序循环。
        public IReadOnlyList<Vec3> PatrolWaypoints = new List<Vec3>();

        // 当前前往的巡逻路径点索引。
        public int PatrolIndex;

        // 到达巡逻路径点后等待结束的时间戳，使用服务端单调时钟。
        public double WaitUntilSeconds;

        // 下次允许近战攻击的时间戳，使用服务端单调时钟。
        public double NextAttackTime;

        // 死亡尸体计划移除的时间戳，使用服务端单调时钟。
        public double CorpseRemoveAtSeconds;

        // 是否已死亡，死亡敌人不参与 AI、命中与攻击。
        public bool IsDead => State == EnemyStateType.Dead;
    }
}
