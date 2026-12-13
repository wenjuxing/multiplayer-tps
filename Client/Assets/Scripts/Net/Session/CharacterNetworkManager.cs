// 管理联网玩家生成和会话资源的生命周期
using Mirror;
using UnityEngine;

public sealed class CharacterNetworkManager : NetworkManager
{
    // 玩家根预制体的资源路径
    private const string PlayerPrefabResourcePath = "Prefabs/Player";

    // 正在创建玩家的连接，用于拦截重复请求
    private readonly ServerPlayerSpawner playerSpawner = new ServerPlayerSpawner();

    // 当前本地客户端拥有的会话资源。
    private readonly ClientSession clientSession = new ClientSession();

    // 敌人装配会话与服务端生成器
    private EnemyFactory enemyFactory;
    private ServerEnemySpawner enemySpawner;

    // 供客户端装配敌人时复用同一会话
    internal EnemyFactory EnemyFactory => enemyFactory;

    // 初始化网络管理器、敌人装配会话并补齐玩家预制体
    public override void Awake()
    {
        base.Awake();
        // 仅为当前管理器建立敌人装配会话与生成器
        if (singleton != this)
            return;

        enemyFactory = new EnemyFactory();
        enemySpawner = new ServerEnemySpawner(enemyFactory);

        // 仅为当前管理器补加载未配置的预制体
        if (playerPrefab != null)
            return;

        playerPrefab = Resources.Load<GameObject>(PlayerPrefabResourcePath);
        if (playerPrefab == null)
            Debug.LogError($"[CharacterNetworkManager] 无法加载玩家根预制体 Resources/{PlayerPrefabResourcePath}。", this);
    }

    // 服务端启动时开始按出生点周期生成敌人
    public override void OnStartServer()
    {
        base.OnStartServer();
        enemySpawner.StartSpawning();
    }

    // 服务端每帧推进敌人生成计时
    public override void Update()
    {
        base.Update();
        // 非单例管理器不持有生成器，无需推进
        if (enemySpawner != null)
            enemySpawner.Tick(Time.deltaTime);
    }

    // 接收连接的玩家生成请求
    public override void OnServerAddPlayer(NetworkConnectionToClient connection)
    {
        // 跳过已有玩家或正在创建玩家的连接
        if (connection.identity != null)
        {
            Debug.LogError($"[CharacterNetworkManager] connection {connection.connectionId} 已有玩家对象。");
            return;
        }

        playerSpawner.AddPlayer(connection.connectionId, playerPrefab, NetworkCharacterAssembly.Instance,
            () => CanRegisterPlayer(connection), GetStartPosition,
            (player, roleId) => RegisterPlayer(connection, player, roleId));
    }

    // 确认等待装配的连接仍属于当前服务端且尚未登记玩家。
    private bool CanRegisterPlayer(NetworkConnectionToClient connection) {
        return NetworkServer.active &&
            NetworkServer.connections.TryGetValue(connection.connectionId, out NetworkConnectionToClient activeConnection) &&
            activeConnection == connection && connection.identity == null;
    }

    // 在网络生成前写入角色 ID，再把玩家交给 Mirror 分配所有权。
    private bool RegisterPlayer(NetworkConnectionToClient connection, GameObject player, string roleId) {
        if (!player.TryGetComponent(out NetworkHeroAppearance appearance)) {
            Debug.LogError("[CharacterNetworkManager] Player 根预制体缺少 NetworkHeroAppearance。", player);
            return false;
        }

        appearance.SetRoleIdOnServer(roleId);
        player.name = $"{player.name} [connId={connection.connectionId}]";
        return NetworkServer.AddPlayerForConnection(connection, player);
    }

    // 清理断开连接的玩家生成标记和等待中的认证请求
    public override void OnServerDisconnect(NetworkConnectionToClient connection)
    {
        if (connection != null) {
            playerSpawner.Cancel(connection.connectionId);
            if (authenticator is AccountAuthenticator accountAuthenticator)
                accountAuthenticator.HandleServerDisconnect(connection);
        }
        base.OnServerDisconnect(connection);
    }

    // 服务端停止时清除生成记录并释放角色与敌人资源
    public override void OnStopServer()
    {
        // 先作废在途生成，再释放资源
        enemySpawner.CancelAll();
        playerSpawner.CancelAll();
        base.OnStopServer();
        if (CharacterFactory.Instance != null)
            CharacterFactory.Instance.ReleaseSessionAssets();
        enemyFactory.ReleaseSessionAssets();
    }

    // 客户端启动时预加载武器特效
    public override void OnStartClient() {
        base.OnStartClient();
        clientSession.Start(mode == NetworkManagerMode.ClientOnly);
    }

    // 客户端停止时释放武器特效和角色资源
    public override void OnStopClient()
    {
        bool releaseCharacterAssets = clientSession.Stop();
        base.OnStopClient();

        // 纯客户端释放角色与敌人资源，Host 的资源归服务端停止路径。
        if (!releaseCharacterAssets)
            return;

        if (CharacterFactory.Instance != null)
            CharacterFactory.Instance.ReleaseSessionAssets();
        enemyFactory.ReleaseSessionAssets();
    }

    // 场景卸载时结束敌人装配会话
    public override void OnDestroy()
    {
        base.OnDestroy();
        if (enemyFactory != null)
            enemyFactory.ReleaseSessionAssets();
    }
}
