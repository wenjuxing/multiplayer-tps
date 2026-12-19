using System;
using System.IO;
using Fantasy;
using FPSGame.Shared.Level;
using FPSGame.Shared.Simulation;
using UnityEngine;

namespace FPSGame.Client
{
    // 启动 Fantasy 客户端，连接本地开发服并驱动单玩家移动预测与简单表现
    public sealed class FantasyBootstrap : MonoBehaviour
    {
        // 关卡文件名，与服务端 Data/Levels 下的导出文件一致
        private const string LevelSceneName = "TestScene";

        // 第一人称相机相对胶囊中心的眼高偏移，单位为米
        private const float EyeHeightOffset = 0.7f;

        // 当前客户端连接，停止 Play 时关闭
        private FantasyConnection connection;

        // 本地玩家的预测与回滚重放
        private PredictedPlayer predictedPlayer;

        // 30 Hz 输入采样与发送
        private InputSampler inputSampler;

        // 简单胶囊本地玩家对象
        private GameObject localPlayer;

        // 跟随本地玩家的主相机
        private Camera followCamera;

        // 创建 [Fantasy] 宿主对象、连接登录并初始化移动世界
        private async void Start()
        {
            try
            {
                // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
                Fantasy.Client.Start();
                Debug.Log("[Fantasy] Client started");

                connection = new FantasyConnection();
                connection.Disconnected += HandleDisconnected;
                await connection.ConnectAsync("127.0.0.1", 20000);

                // 登录失败时 ConnectAsync 已释放连接，不初始化移动世界
                if (connection.Session == null)
                {
                    return;
                }

                InitializeWorld();
            }
            catch (Exception e)
            {
                // 连接超时或服务器未启动时打印原因，不留下未处理异常
                Debug.LogError($"[Fantasy] Connect failed: {e}");
                CleanupWorld();
                connection?.Dispose();
                connection = null;
            }
        }

        // 每帧驱动输入采样与本地预测表现
        private void Update()
        {
            if (inputSampler != null)
            {
                inputSampler.Update(Time.deltaTime);
            }

            UpdatePresentation();
        }

        // 读取关卡 JSON 构建共享碰撞，创建预测对象、胶囊本地玩家与相机跟随
        private void InitializeWorld()
        {
            LevelData data;
            CollisionWorld collision;
            try
            {
                // Windows 编辑器与出包可直接按文件路径读取 StreamingAssets 中的关卡
                var path = Path.Combine(Application.streamingAssetsPath, "Levels", LevelSceneName + ".json");
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("Level file not found", path);
                }

                var json = File.ReadAllText(path);
                data = JsonUtility.FromJson<LevelData>(json);
                if (data == null)
                {
                    throw new InvalidDataException($"Level file is empty: {path}");
                }

                collision = CollisionWorld.FromLevel(data);
            }
            catch (Exception e)
            {
                // 关卡加载失败时保持连接，但不启动预测与输入
                Debug.LogError($"[Level] load failed: {e}");
                return;
            }

            predictedPlayer = new PredictedPlayer(collision);
            predictedPlayer.SetPlayerId(connection.PlayerId);
            inputSampler = new InputSampler(connection, predictedPlayer);
            connection.SnapshotReceived += HandleSnapshot;

            // 创建简单胶囊表示本地玩家，缩放对应共享胶囊半径 0.4 与高度 1.8
            localPlayer = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            localPlayer.name = "LocalPlayer";
            localPlayer.transform.localScale = new Vector3(
                PlayerMotor.PlayerRadius * 2f,
                PlayerMotor.PlayerHeight * 0.5f,
                PlayerMotor.PlayerRadius * 2f);

            // 移除胶囊自带碰撞体，移动完全由共享模拟计算
            var primitiveCollider = localPlayer.GetComponent<Collider>();
            if (primitiveCollider != null)
            {
                Destroy(primitiveCollider);
            }

            localPlayer.transform.position = ToVector3(predictedPlayer.Position);
            followCamera = Camera.main;

            // 锁定并隐藏光标，用于采集鼠标视角
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            UpdatePresentation();
            Debug.Log($"[World] local player ready playerId={connection.PlayerId} spawn={predictedPlayer.Position} boxes={collision.BoxCount} capsules={collision.CapsuleCount}");
        }

        // 收到快照后执行回滚与重放
        private void HandleSnapshot(SnapshotFrame frame)
        {
            if (predictedPlayer != null)
            {
                predictedPlayer.ApplySnapshot(frame);
            }
        }

        // 服务端断开时清理本地玩家与输入
        private void HandleDisconnected(SessionDisconnectReason reason)
        {
            CleanupWorld();
        }

        // 把预测位置与视角同步到胶囊和跟随相机
        private void UpdatePresentation()
        {
            if (predictedPlayer == null)
            {
                return;
            }

            var position = ToVector3(predictedPlayer.Position);
            if (localPlayer != null)
            {
                localPlayer.transform.position = position;
            }

            // 第一人称相机位于胶囊眼高，旋转由水平与垂直视角决定
            if (followCamera != null)
            {
                followCamera.transform.position = position + Vector3.up * EyeHeightOffset;
                followCamera.transform.rotation = Quaternion.Euler(
                    predictedPlayer.Pitch * Mathf.Rad2Deg,
                    predictedPlayer.Yaw * Mathf.Rad2Deg,
                    0f);
            }
        }

        // 清理本地胶囊、输入采样与光标状态
        private void CleanupWorld()
        {
            if (connection != null)
            {
                connection.SnapshotReceived -= HandleSnapshot;
            }

            if (localPlayer != null)
            {
                Destroy(localPlayer);
                localPlayer = null;
            }

            inputSampler = null;
            predictedPlayer = null;
            followCamera = null;

            // 恢复系统光标，避免退出 Play 后光标保持锁定
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // 把共享向量转换为 Unity 向量用于显示
        private static Vector3 ToVector3(Vec3 value)
        {
            return new Vector3(value.X, value.Y, value.Z);
        }

        // 停止 Play 或销毁对象时清理并关闭连接
        private void OnDestroy()
        {
            CleanupWorld();
            if (connection != null)
            {
                connection.Disconnected -= HandleDisconnected;
                connection.Dispose();
                connection = null;
            }
        }
    }
}
