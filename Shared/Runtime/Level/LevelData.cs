using System;
using System.Collections.Generic;

namespace FPSGame.Shared.Level
{
    // 描述关卡静态碰撞与出生点，供 Unity 导出和纯 C# 服务端共同读取。
    [Serializable]
    public sealed class LevelData
    {
        // 场景名，与导出文件名保持一致。
        public string scene = string.Empty;

        // 玩家出生点，使用 Unity 世界坐标。
        public Vector3Data spawn = new Vector3Data();

        // 静态盒体碰撞列表，包含由 MeshCollider 近似得到的盒体。
        public List<BoxData> boxes = new List<BoxData>();

        // 静态胶囊碰撞列表，胶囊轴为本地 Y 轴。
        public List<CapsuleData> capsules = new List<CapsuleData>();

        // 敌人刷新点列表，导出场景中的 EnemySpawnPoint；旧关卡文件缺少该字段时按空列表处理。
        public List<EnemySpawnData> enemySpawns = new List<EnemySpawnData>();
    }

    // 敌人刷新点，记录敌人类型键与刷新世界坐标。
    [Serializable]
    public sealed class EnemySpawnData
    {
        // 敌人类型键，对应 EnemyCatalog 中的 enemyId。
        public string enemyId = string.Empty;

        // 刷新点世界坐标 X 分量。
        public float x;

        // 刷新点世界坐标 Y 分量。
        public float y;

        // 刷新点世界坐标 Z 分量。
        public float z;
    }

    // 三维坐标，字段名与 JSON 保持一致。
    [Serializable]
    public struct Vector3Data
    {
        // 世界坐标 X 分量。
        public float x;

        // 世界坐标 Y 分量。
        public float y;

        // 世界坐标 Z 分量。
        public float z;
    }

    // 带旋转的世界空间盒体，尺寸为完整尺寸而不是半尺寸。
    [Serializable]
    public sealed class BoxData
    {
        // 盒体中心的世界坐标 X 分量。
        public float cx;

        // 盒体中心的世界坐标 Y 分量。
        public float cy;

        // 盒体中心的世界坐标 Z 分量。
        public float cz;

        // 盒体 X 轴完整尺寸。
        public float sx;

        // 盒体 Y 轴完整尺寸。
        public float sy;

        // 盒体 Z 轴完整尺寸。
        public float sz;

        // 旋转四元数 X 分量。
        public float qx;

        // 旋转四元数 Y 分量。
        public float qy;

        // 旋转四元数 Z 分量。
        public float qz;

        // 旋转四元数 W 分量。
        public float qw = 1f;
    }

    // 沿本地 Y 轴延伸的世界空间胶囊，高度为完整高度。
    [Serializable]
    public sealed class CapsuleData
    {
        // 胶囊中心的世界坐标 X 分量。
        public float cx;

        // 胶囊中心的世界坐标 Y 分量。
        public float cy;

        // 胶囊中心的世界坐标 Z 分量。
        public float cz;

        // 胶囊半径，使用世界单位。
        public float radius;

        // 胶囊完整高度，包含两端半球。
        public float height;

        // 旋转四元数 X 分量。
        public float qx;

        // 旋转四元数 Y 分量。
        public float qy;

        // 旋转四元数 Z 分量。
        public float qz;

        // 旋转四元数 W 分量。
        public float qw = 1f;
    }
}
