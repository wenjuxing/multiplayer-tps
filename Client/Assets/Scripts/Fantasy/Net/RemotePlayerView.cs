using UnityEngine;

namespace FPSGame.Client
{
    // 表示单个远端玩家在客户端的胶囊视图，负责位置、朝向、颜色与销毁释放。
    public sealed class RemotePlayerView
    {
        // 玩家编号，用于按快照采样。
        public long PlayerId { get; }

        // 最近一次出现在快照中的本地接收时间，用于超时销毁。
        public double LastSeenTime { get; set; }

        // 胶囊根物体。
        private readonly GameObject root;

        // 运行时创建的材质实例，销毁时需要释放。
        private readonly Material material;

        // 胶囊的 Transform，缓存后减少每帧查找。
        private readonly Transform cachedTransform;

        // 为指定玩家创建胶囊视图，颜色由玩家编号决定并与本地玩家默认白色区分。
        public RemotePlayerView(long playerId, float x, float y, float z, float yaw)
        {
            PlayerId = playerId;
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = $"RemotePlayer_{playerId}";

            // 缩放对应共享胶囊半径 0.4 与高度 1.8，与本地胶囊一致。
            root.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);

            // 移除胶囊自带碰撞体，移动与表现不依赖 Unity 物理。
            var primitiveCollider = root.GetComponent<Collider>();
            if (primitiveCollider != null)
            {
                UnityEngine.Object.Destroy(primitiveCollider);
            }

            // 按玩家编号的黄金比例色相生成稳定颜色，所有客户端对同一玩家颜色一致。
            // 使用 Resources 中的 URP Lit 模板材质，避免 CreatePrimitive 默认材质在 URP 下显示为粉红色。
            var primitiveRenderer = root.GetComponent<Renderer>();
            if (primitiveRenderer != null)
            {
                material = CreateMaterial(CreateColor(playerId));
                primitiveRenderer.sharedMaterial = material;
            }

            cachedTransform = root.transform;
            SetTransform(x, y, z, yaw);
        }

        // 用插值结果设置胶囊中心位置与绕 Y 轴朝向。
        public void SetTransform(float x, float y, float z, float yaw)
        {
            cachedTransform.position = new Vector3(x, y, z);
            cachedTransform.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
        }

        // 销毁胶囊物体与运行时材质实例，释放引用。
        public void Dispose()
        {
            if (material != null)
            {
                UnityEngine.Object.Destroy(material);
            }

            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        // 使用 URP Lit 模板材质创建独立材质实例并设置颜色，本地与远端胶囊共用。
        public static Material CreateMaterial(Color color)
        {
            var template = Resources.Load<Material>("CapsuleBase");
            var created = new Material(template);
            created.color = color;
            return created;
        }

        // 按玩家编号计算稳定的高饱和颜色，与本地胶囊的默认白色区分。
        public static Color CreateColor(long playerId)
        {
            // 黄金比例散列让连续编号的色相尽量分散。
            var hue = (playerId * 0.6180339887f) % 1f;
            if (hue < 0f)
            {
                hue += 1f;
            }

            return Color.HSVToRGB(hue, 0.65f, 0.9f);
        }
    }
}
