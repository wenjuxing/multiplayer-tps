// 把当前 Unity 场景中的静态碰撞体导出为客户端与服务端共用的 JSON。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FPSGame.Shared.Level;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// 提供 Editor 菜单与批处理入口，负责收集碰撞体并写入两份关卡文件。
public static class LevelCollisionExporter
{
    // 客户端关卡文件相对 Assets 的目录。
    private const string ClientLevelsRelativeDirectory = "Resources/Levels";

    // 服务端关卡文件相对仓库根目录的目录。
    private const string ServerLevelsRelativeDirectory = "Server/Game.Server/Data/Levels";

    // 批处理导出时使用的专用关卡源场景路径。
    private const string FantasyArenaScenePath = "Assets/Scenes/Levels/FantasyArena.unity";

    // 场景中找不到 Spawn 时使用的默认出生点。
    private static readonly Vector3 DefaultSpawn = new Vector3(0f, 1f, 0f);

    // MeshCollider 近似为盒体时的最小厚度，避免平面碰撞体没有厚度。
    private const float MinimumMeshThickness = 0.1f;

    // 菜单入口：导出当前打开场景的静态碰撞。
    [MenuItem("Tools/Fantasy/Export Level Collision")]
    private static void ExportCurrentSceneMenu()
    {
        ExportCurrentScene();
    }

    // 批处理入口：打开 FantasyArena 后导出，供命令行重复生成关卡文件。
    public static void ExportFantasyArenaBatch()
    {
        EditorSceneManager.OpenScene(FantasyArenaScenePath, OpenSceneMode.Single);
        if (!ExportCurrentScene())
        {
            throw new InvalidOperationException("Level collision export failed.");
        }
    }

    // 导出当前场景，成功返回 true，失败时在 Console 输出原因并返回 false。
    public static bool ExportCurrentScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[Level] export failed: no scene is currently open.");
            return false;
        }

        // 收集场景中的静态碰撞体，并固定按层级路径排序，保证重复导出结果稳定。
        var data = CollectLevelData(scene);

        // 客户端文件放在 Resources，由 Android 和 Windows 统一以内置资源读取。
        var clientPath = Path.Combine(Application.dataPath, ClientLevelsRelativeDirectory, $"{data.scene}.json");

        // 服务端文件放在仓库内的 Data 目录，由 csproj 复制到输出目录。
        var repositoryRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        var serverPath = Path.Combine(repositoryRoot, ServerLevelsRelativeDirectory, $"{data.scene}.json");

        WriteJson(clientPath, data);
        WriteJson(serverPath, data);
        AssetDatabase.Refresh();

        Debug.Log($"[Level] exported {data.scene}: boxes={data.boxes.Count} capsules={data.capsules.Count} " +
                  $"enemySpawns={data.enemySpawns.Count} " +
                  $"spawn=({data.spawn.x:0.###},{data.spawn.y:0.###},{data.spawn.z:0.###})\n" +
                  $"  client={clientPath}\n  server={serverPath}");
        return true;
    }

    // 从场景收集出生点、静态碰撞体与敌人刷新点。
    private static LevelData CollectLevelData(Scene scene)
    {
        var data = new LevelData
        {
            scene = scene.name,
            boxes = new List<BoxData>(),
            capsules = new List<CapsuleData>(),
            enemySpawns = new List<EnemySpawnData>()
        };

        // 出生点优先使用名为 Spawn 的 Transform，找不到时退回默认值。
        var spawn = FindSpawn(scene);
        var spawnPosition = spawn != null ? spawn.position : DefaultSpawn;
        data.spawn = new Vector3Data { x = spawnPosition.x, y = spawnPosition.y, z = spawnPosition.z };

        // 收集所有根对象下的碰撞体，包括未激活对象，后续再按启用状态过滤。
        var colliders = new List<Collider>();
        foreach (var root in scene.GetRootGameObjects())
        {
            colliders.AddRange(root.GetComponentsInChildren<Collider>(true));
        }
        colliders.Sort((left, right) => string.CompareOrdinal(GetHierarchyPath(left.transform), GetHierarchyPath(right.transform)));

        foreach (var collider in colliders)
        {
            // 只导出启用、非 Trigger 且对象处于激活状态的碰撞体。
            if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy)
            {
                continue;
            }

            // 玩家和敌人属于动态对象，不作为静态关卡碰撞导出。
            if (IsDynamicObject(collider))
            {
                continue;
            }

            switch (collider)
            {
                case BoxCollider box:
                    data.boxes.Add(ExportBox(box));
                    break;
                case CapsuleCollider capsule:
                    data.capsules.Add(ExportCapsule(capsule));
                    break;
                case MeshCollider mesh:
                    if (TryExportMesh(mesh, out var meshBox))
                    {
                        data.boxes.Add(meshBox);
                    }
                    break;
            }
        }

        // 收集场景中的敌人刷新点，按层级路径排序保证重复导出结果稳定。
        var spawnTransforms = new List<Transform>();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (transform.gameObject.activeInHierarchy && transform.GetComponent<EnemySpawnPoint>() != null)
                {
                    spawnTransforms.Add(transform);
                }
            }
        }
        spawnTransforms.Sort((left, right) => string.CompareOrdinal(GetHierarchyPath(left), GetHierarchyPath(right)));
        foreach (var transform in spawnTransforms)
        {
            var spawnPoint = transform.GetComponent<EnemySpawnPoint>();
            var enemySpawnPosition = transform.position;
            data.enemySpawns.Add(new EnemySpawnData
            {
                enemyId = spawnPoint.EnemyId,
                x = enemySpawnPosition.x,
                y = enemySpawnPosition.y,
                z = enemySpawnPosition.z
            });
        }

        return data;
    }

    // 查找场景中名为 Spawn 的 Transform，找不到返回 null。
    private static Transform FindSpawn(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (transform.name == "Spawn")
                {
                    return transform;
                }
            }
        }
        return null;
    }

    // 判断碰撞体是否挂在玩家、敌人或 CharacterController 等动态对象上。
    private static bool IsDynamicObject(Collider collider)
    {
        if (collider.GetComponentInParent<CharacterController>() != null)
        {
            return true;
        }

        // 沿父级检查标签，避免把玩家模型或敌人子物体上的碰撞体导出。
        var current = collider.transform;
        while (current != null)
        {
            if (current.gameObject.tag == "Player" || current.gameObject.tag == "Enemy")
            {
                return true;
            }
            current = current.parent;
        }
        return false;
    }

    // 把 BoxCollider 转换为世界空间盒体。
    private static BoxData ExportBox(BoxCollider box)
    {
        var transform = box.transform;
        var center = transform.TransformPoint(box.center);
        var size = Vector3.Scale(transform.lossyScale, box.size);
        var rotation = transform.rotation;

        // 负缩放会让尺寸变成负数，这里取绝对值。
        return new BoxData
        {
            cx = center.x,
            cy = center.y,
            cz = center.z,
            sx = Mathf.Abs(size.x),
            sy = Mathf.Abs(size.y),
            sz = Mathf.Abs(size.z),
            qx = rotation.x,
            qy = rotation.y,
            qz = rotation.z,
            qw = rotation.w
        };
    }

    // 把 CapsuleCollider 转换为世界空间胶囊，统一让胶囊轴对齐本地 Y 轴。
    private static CapsuleData ExportCapsule(CapsuleCollider capsule)
    {
        var transform = capsule.transform;
        var center = transform.TransformPoint(capsule.center);
        var scale = transform.lossyScale;
        var rotation = transform.rotation;
        float radius;
        float height;

        // 根据胶囊方向选择高度轴和半径平面，并旋转四元数使本地 Y 轴指向原方向。
        switch (capsule.direction)
        {
            case 0:
                radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                height = capsule.height * Mathf.Abs(scale.x);
                rotation *= Quaternion.Euler(0f, 0f, -90f);
                break;
            case 2:
                radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                height = capsule.height * Mathf.Abs(scale.z);
                rotation *= Quaternion.Euler(90f, 0f, 0f);
                break;
            default:
                radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                height = capsule.height * Mathf.Abs(scale.y);
                break;
        }

        return new CapsuleData
        {
            cx = center.x,
            cy = center.y,
            cz = center.z,
            radius = radius,
            height = height,
            qx = rotation.x,
            qy = rotation.y,
            qz = rotation.z,
            qw = rotation.w
        };
    }

    // 把静态 MeshCollider 的网格包围盒近似成盒体。
    private static bool TryExportMesh(MeshCollider meshCollider, out BoxData box)
    {
        box = new BoxData();
        var mesh = meshCollider.sharedMesh;
        if (mesh == null)
        {
            Debug.LogWarning($"[Level] skipped MeshCollider without mesh: {GetHierarchyPath(meshCollider.transform)}");
            return false;
        }

        // 使用网格本地包围盒，经 Transform 转换到世界空间。
        var transform = meshCollider.transform;
        var bounds = mesh.bounds;
        var center = transform.TransformPoint(bounds.center);
        var rotation = transform.rotation;

        // 平面网格在本地某个轴上厚度为 0，先在本地空间抬到最小厚度再缩放。
        var localSize = new Vector3(
            Mathf.Max(Mathf.Abs(bounds.size.x), MinimumMeshThickness),
            Mathf.Max(Mathf.Abs(bounds.size.y), MinimumMeshThickness),
            Mathf.Max(Mathf.Abs(bounds.size.z), MinimumMeshThickness));
        var size = Vector3.Scale(transform.lossyScale, localSize);

        box = new BoxData
        {
            cx = center.x,
            cy = center.y,
            cz = center.z,
            sx = Mathf.Abs(size.x),
            sy = Mathf.Abs(size.y),
            sz = Mathf.Abs(size.z),
            qx = rotation.x,
            qy = rotation.y,
            qz = rotation.z,
            qw = rotation.w
        };
        return true;
    }

    // 把关卡数据写成无 BOM 的 UTF-8 JSON，并创建缺失目录。
    private static void WriteJson(string path, LevelData data)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(path, JsonUtility.ToJson(data, true), new UTF8Encoding(false));
    }

    // 拼接对象的层级路径，用于稳定排序和日志定位。
    private static string GetHierarchyPath(Transform transform)
    {
        var parts = new List<string>();
        var current = transform;
        while (current != null)
        {
            parts.Add(current.name);
            current = current.parent;
        }
        parts.Reverse();
        return string.Join("/", parts);
    }
}
