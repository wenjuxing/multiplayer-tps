// 在 Mirror 连接握手阶段处理账号注册、登录与失败限次。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mirror;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AccountAuthenticator : NetworkAuthenticator {
    // 单个连接允许的登录失败次数。
    private const int MaxFailuresPerConnection = 5;
    // 未认证连接的最长存活时间。
    private const float UnauthenticatedLifetimeSeconds = 120f;
    // 达到失败上限后延迟断开的时间，保证响应能送达。
    private const float DisconnectDelaySeconds = 0.75f;

    // 服务端账号服务；数据库配置缺失时保持 null。
    private AccountService accountService;
    // 等待认证的连接状态，按 connectionId 保存。
    private readonly Dictionary<int, PendingAuth> pendingConnections = new Dictionary<int, PendingAuth>();

    // 客户端待发送的凭据。
    private string pendingUsername;
    private string pendingPassword;
    private bool pendingRegister;
    private bool awaitingResponse;

    // 客户端状态事件，供登录界面刷新提示。
    internal event Action LoginSucceeded;
    internal event Action<byte, string> LoginFailed;
    internal event Action RegisterSucceeded;
    internal event Action<byte, string> RegisterFailed;

    // 服务端启动时创建账号服务并注册未认证消息处理。
    public override void OnStartServer() {
        base.OnStartServer();
        CreateAccountService();

        NetworkServer.RegisterHandler<LoginRequestMessage>(OnLoginRequest, false);
        NetworkServer.RegisterHandler<RegisterRequestMessage>(OnRegisterRequest, false);
    }

    // 服务端停止时注销消息并取消所有等待中的连接。
    public override void OnStopServer() {
        NetworkServer.UnregisterHandler<LoginRequestMessage>();
        NetworkServer.UnregisterHandler<RegisterRequestMessage>();

        foreach (PendingAuth pending in pendingConnections.Values) {
            pending.Cancellation.Cancel();
            if (!pending.InFlight)
                pending.Cancellation.Dispose();
        }

        pendingConnections.Clear();
        accountService = null;
        base.OnStopServer();
    }

    // 新连接先登记为等待认证，不立即放行。
    public override void OnServerAuthenticate(NetworkConnectionToClient conn) {
        pendingConnections[conn.connectionId] = new PendingAuth(Time.unscaledTime + UnauthenticatedLifetimeSeconds);
    }

    // 连接断开时取消仍在进行的登录并移除等待状态。
    internal void HandleServerDisconnect(NetworkConnectionToClient conn) {
        if (conn != null)
            RemovePending(conn.connectionId);
    }

    // 定期清理超时或已经断开的未认证连接。
    private void Update() {
        if (!NetworkServer.active || pendingConnections.Count == 0)
            return;

        float now = Time.unscaledTime;
        int[] connectionIds = new int[pendingConnections.Count];
        pendingConnections.Keys.CopyTo(connectionIds, 0);

        foreach (int connectionId in connectionIds) {
            if (!pendingConnections.TryGetValue(connectionId, out PendingAuth pending))
                continue;

            // 连接已经不在服务端列表里时直接丢弃等待状态。
            if (!NetworkServer.connections.TryGetValue(connectionId, out NetworkConnectionToClient activeConnection)) {
                RemovePending(connectionId);
                continue;
            }

            // 超过认证时限仍未登录则断开。
            if (now >= pending.Deadline) {
                RemovePending(connectionId);
                activeConnection.Disconnect();
            }
        }
    }

    // 处理登录请求；只有未认证连接可以调用。
    private void OnLoginRequest(NetworkConnectionToClient conn, LoginRequestMessage message) {
        if (!TryBeginRequest(conn, out PendingAuth pending))
            return;

        _ = HandleLoginAsync(conn, pending, message);
    }

    // 处理注册请求；注册不会让连接通过认证。
    private void OnRegisterRequest(NetworkConnectionToClient conn, RegisterRequestMessage message) {
        if (!TryBeginRequest(conn, out PendingAuth pending))
            return;

        _ = HandleRegisterAsync(conn, pending, message);
    }

    // 检查连接仍在等待认证且当前没有进行中的请求。
    private bool TryBeginRequest(NetworkConnectionToClient conn, out PendingAuth pending) {
        pending = null;
        if (!NetworkServer.active || conn == null || conn.isAuthenticated)
            return false;

        if (!pendingConnections.TryGetValue(conn.connectionId, out pending) || pending.InFlight)
            return false;

        pending.InFlight = true;
        return true;
    }

    // 等待账号服务校验登录，并在连接仍有效时返回结果。
    private async Task HandleLoginAsync(NetworkConnectionToClient conn, PendingAuth pending, LoginRequestMessage message) {
        try {
            LoginOutcome outcome;
            if (accountService == null)
                outcome = new LoginOutcome(LoginResult.ServiceUnavailable);
            else
                outcome = await accountService.LoginAsync(message.Username, message.Password, pending.Cancellation.Token);

            // 等待期间连接可能已经断开或已被认证。
            if (!IsPendingConnection(conn, pending))
                return;

            // 登录成功才接受认证，并把账号绑定到连接。
            if (outcome.Result == LoginResult.Success) {
                RemovePending(conn.connectionId);
                conn.authenticationData = outcome.Account;
                conn.Send(new LoginResponseMessage {
                    Code = (byte)AuthResponseCode.Success,
                    Message = "登录成功"
                });
                ServerAccept(conn);
                return;
            }

            // 失败时保留连接，允许在限次内重试。
            conn.Send(new LoginResponseMessage {
                Code = MapLoginResult(outcome.Result),
                Message = GetLoginMessage(outcome.Result)
            });

            // 服务不可用不是凭据错误，不计入连接失败次数。
            if (outcome.Result != LoginResult.ServiceUnavailable) {
                pending.FailedAttempts++;
                if (pending.FailedAttempts >= MaxFailuresPerConnection) {
                    RemovePending(conn.connectionId);
                    StartCoroutine(DisconnectAfterDelay(conn));
                }
            }
        } catch (OperationCanceledException) {
            // 连接断开或服务端停止时不再回包。
        } catch (Exception exception) {
            Debug.LogError($"[AccountAuthenticator] 登录处理失败，connId={conn.connectionId}\n{exception}");
        } finally {
            FinishRequest(conn.connectionId, pending);
        }
    }

    // 等待账号服务创建账号，并把结果返回给客户端。
    private async Task HandleRegisterAsync(NetworkConnectionToClient conn, PendingAuth pending, RegisterRequestMessage message) {
        try {
            RegisterResult result;
            if (accountService == null)
                result = RegisterResult.ServiceUnavailable;
            else
                result = await accountService.RegisterAsync(message.Username, message.Password, pending.Cancellation.Token);

            // 等待期间连接可能已经断开或已被认证。
            if (!IsPendingConnection(conn, pending))
                return;

            conn.Send(new RegisterResponseMessage {
                Code = MapRegisterResult(result),
                Message = GetRegisterMessage(result)
            });
        } catch (OperationCanceledException) {
            // 连接断开或服务端停止时不再回包。
        } catch (Exception exception) {
            Debug.LogError($"[AccountAuthenticator] 注册处理失败，connId={conn.connectionId}\n{exception}");
        } finally {
            FinishRequest(conn.connectionId, pending);
        }
    }

    // 判断连接仍然是当前等待认证的连接。
    private bool IsPendingConnection(NetworkConnectionToClient conn, PendingAuth pending) {
        return this != null &&
            NetworkServer.active &&
            conn != null &&
            !conn.isAuthenticated &&
            pendingConnections.TryGetValue(conn.connectionId, out PendingAuth current) &&
            current == pending;
    }

    // 请求结束后恢复重试状态；连接已移除时释放取消源。
    private void FinishRequest(int connectionId, PendingAuth pending) {
        if (pendingConnections.TryGetValue(connectionId, out PendingAuth current) && current == pending) {
            pending.InFlight = false;
            return;
        }

        pending.Cancellation.Dispose();
    }

    // 移除等待状态；没有进行中的请求时立即释放取消源。
    private void RemovePending(int connectionId) {
        if (!pendingConnections.TryGetValue(connectionId, out PendingAuth pending))
            return;

        pendingConnections.Remove(connectionId);
        pending.Cancellation.Cancel();
        if (!pending.InFlight)
            pending.Cancellation.Dispose();
    }

    // 等待响应送达后再断开达到失败上限的连接。
    private IEnumerator DisconnectAfterDelay(NetworkConnectionToClient conn) {
        yield return new WaitForSecondsRealtime(DisconnectDelaySeconds);

        if (NetworkServer.active && conn != null &&
            NetworkServer.connections.TryGetValue(conn.connectionId, out NetworkConnectionToClient activeConnection) &&
            activeConnection == conn) {
            conn.Disconnect();
        }
    }

    // 按连接串配置创建账号服务；配置缺失时保持 null。
    private void CreateAccountService() {
        string connectionString = DatabaseConnectionConfig.Resolve(out string source);
        if (connectionString == null) {
            Debug.LogWarning("[AccountAuthenticator] 未找到数据库连接串，登录与注册将返回服务暂不可用。");
            return;
        }

        // 只记录连接串来源，不输出连接串内容。
        Debug.Log($"[AccountAuthenticator] 数据库连接串来源: {source}");

        try {
            MySqlConnectionFactory factory = new MySqlConnectionFactory(connectionString);
            PlayerAccountRepository repository = new PlayerAccountRepository(factory);
            PasswordHasher hasher = new PasswordHasher();
            LoginAttemptLimiter limiter = new LoginAttemptLimiter();
            accountService = new AccountService(repository, hasher, limiter,
                exception => Debug.LogError($"[AccountAuthenticator] 账号存储失败\n{exception}"));
        } catch (Exception exception) {
            // 初始化失败时保持服务端运行，让登录明确返回服务不可用。
            Debug.LogError($"[AccountAuthenticator] 账号服务初始化失败\n{exception}");
            accountService = null;
        }
    }

    // 客户端启动时注册响应处理；此时连接尚未认证。
    public override void OnStartClient() {
        base.OnStartClient();
        NetworkClient.RegisterHandler<LoginResponseMessage>(OnLoginResponse, false);
        NetworkClient.RegisterHandler<RegisterResponseMessage>(OnRegisterResponse, false);
        NetworkClient.OnDisconnectedEvent -= HandleClientDisconnected;
        NetworkClient.OnDisconnectedEvent += HandleClientDisconnected;
    }

    // 客户端停止时注销响应处理。
    public override void OnStopClient() {
        NetworkClient.UnregisterHandler<LoginResponseMessage>();
        NetworkClient.UnregisterHandler<RegisterResponseMessage>();
        NetworkClient.OnDisconnectedEvent -= HandleClientDisconnected;
        base.OnStopClient();
    }

    // 连接建立后发送登录界面准备好的请求。
    public override void OnClientAuthenticate() {
        SendPendingRequest();
    }

    // 登录界面调用：连接后登录。
    internal void RequestLogin(string username, string password) {
        if (awaitingResponse)
            return;

        pendingUsername = username;
        pendingPassword = password;
        pendingRegister = false;
        awaitingResponse = true;
        StartOrSend();
    }

    // 登录界面调用：连接后注册。
    internal void RequestRegister(string username, string password) {
        if (awaitingResponse)
            return;

        pendingUsername = username;
        pendingPassword = password;
        pendingRegister = true;
        awaitingResponse = true;
        StartOrSend();
    }

    // 连接断开或登录界面重置时清空待发送状态。
    internal void CancelPendingRequest() {
        awaitingResponse = false;
        pendingPassword = null;
    }

    // 已连接时直接发送请求，否则启动客户端等待连接。
    private void StartOrSend() {
        if (NetworkClient.isConnected) {
            SendPendingRequest();
            return;
        }

        NetworkManager manager = NetworkManager.singleton;
        if (manager == null) {
            Debug.LogError("[AccountAuthenticator] 找不到 NetworkManager，无法发起登录。");
            awaitingResponse = false;
            LoginFailed?.Invoke((byte)AuthResponseCode.ServiceUnavailable, "客户端网络未就绪");
            return;
        }

        // 连接尚在进行时等待 OnClientAuthenticate 发送。
        if (!NetworkClient.active)
            manager.StartClient();
    }

    // 按当前请求类型发送登录或注册消息。
    private void SendPendingRequest() {
        if (string.IsNullOrEmpty(pendingUsername) || pendingPassword == null)
            return;

        if (pendingRegister) {
            NetworkClient.Send(new RegisterRequestMessage {
                Username = pendingUsername,
                Password = pendingPassword
            });
        } else {
            NetworkClient.Send(new LoginRequestMessage {
                Username = pendingUsername,
                Password = pendingPassword
            });
        }
    }

    // 处理登录响应；成功后接受认证，失败保留连接供重试。
    private void OnLoginResponse(LoginResponseMessage message) {
        awaitingResponse = false;
        pendingPassword = null;

        if (message.Code == (byte)AuthResponseCode.Success) {
            ClientAccept();
            LoginSucceeded?.Invoke();
            return;
        }

        LoginFailed?.Invoke(message.Code, message.Message);
    }

    // 处理注册响应；成功后自动用同一凭据登录。
    private void OnRegisterResponse(RegisterResponseMessage message) {
        if (message.Code == (byte)AuthResponseCode.Success) {
            pendingRegister = false;
            RegisterSucceeded?.Invoke();
            SendPendingRequest();
            return;
        }

        awaitingResponse = false;
        pendingPassword = null;
        RegisterFailed?.Invoke(message.Code, message.Message);
    }

    // 连接在等待响应期间断开时恢复界面状态。
    private void HandleClientDisconnected() {
        if (!awaitingResponse)
            return;

        awaitingResponse = false;
        pendingPassword = null;
        LoginFailed?.Invoke((byte)AuthResponseCode.ServiceUnavailable, "连接已断开");
    }

    // 把登录领域结果映射为线缆结果码。
    private static byte MapLoginResult(LoginResult result) {
        switch (result) {
            case LoginResult.InvalidInput:
                return (byte)AuthResponseCode.InvalidInput;
            case LoginResult.InvalidCredentials:
                return (byte)AuthResponseCode.InvalidCredentials;
            case LoginResult.Locked:
                return (byte)AuthResponseCode.Locked;
            default:
                return (byte)AuthResponseCode.ServiceUnavailable;
        }
    }

    // 返回登录结果对应的玩家提示。
    private static string GetLoginMessage(LoginResult result) {
        switch (result) {
            case LoginResult.InvalidInput:
                return "用户名或密码格式不正确";
            case LoginResult.InvalidCredentials:
                return "用户名或密码错误";
            case LoginResult.Locked:
                return "尝试过多，请稍后再试";
            default:
                return "服务暂不可用";
        }
    }

    // 把注册领域结果映射为线缆结果码。
    private static byte MapRegisterResult(RegisterResult result) {
        switch (result) {
            case RegisterResult.Success:
                return (byte)AuthResponseCode.Success;
            case RegisterResult.InvalidInput:
                return (byte)AuthResponseCode.InvalidInput;
            case RegisterResult.UsernameTaken:
                return (byte)AuthResponseCode.UsernameTaken;
            default:
                return (byte)AuthResponseCode.ServiceUnavailable;
        }
    }

    // 返回注册结果对应的玩家提示。
    private static string GetRegisterMessage(RegisterResult result) {
        switch (result) {
            case RegisterResult.Success:
                return "注册成功";
            case RegisterResult.InvalidInput:
                return "用户名或密码格式不正确";
            case RegisterResult.UsernameTaken:
                return "用户名已被占用";
            default:
                return "服务暂不可用";
        }
    }

    // 保存单个未认证连接的限次、取消和超时状态。
    private sealed class PendingAuth {
        // 连接级取消源，连接断开时取消。
        internal readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
        // 未认证状态的最晚存活时间。
        internal readonly float Deadline;
        // 当前连接累计的登录失败次数。
        internal int FailedAttempts;
        // 当前是否有请求正在处理。
        internal bool InFlight;

        // 保存超时时间。
        internal PendingAuth(float deadline) {
            Deadline = deadline;
        }
    }
}
