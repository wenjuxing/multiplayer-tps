// 在未认证时显示登录与注册界面，并驱动账号认证请求。
using Mirror;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class LoginPanel : MonoBehaviour {
    // 登录界面的根节点，用于整体显示和隐藏。
    [SerializeField] private GameObject panelRoot;

    // 用户名输入框。
    [SerializeField] private InputField usernameInput;
    // 密码输入框。
    [SerializeField] private InputField passwordInput;
    // 登录按钮。
    [SerializeField] private Button loginButton;
    // 注册按钮。
    [SerializeField] private Button registerButton;
    // 状态提示文本。
    [SerializeField] private Text statusText;
    // 账号认证器；未配置时从 NetworkManager 查找。
    [SerializeField] private AccountAuthenticator authenticator;

    // 是否正在等待服务端响应。
    private bool waitingForResponse;
    // 上一帧界面是否可见，用于进入界面时重置表单。
    private bool wasVisible;

    // 绑定按钮并尝试解析认证器。
    private void Awake() {
        TryResolveAuthenticator();
        if (loginButton != null)
            loginButton.onClick.AddListener(OnLoginClicked);
        if (registerButton != null)
            registerButton.onClick.AddListener(OnRegisterClicked);
    }

    // 启用时订阅断开事件和登录结果事件。
    private void OnEnable() {
        NetworkClient.OnDisconnectedEvent -= OnClientDisconnected;
        NetworkClient.OnDisconnectedEvent += OnClientDisconnected;
        TryResolveAuthenticator();
        SubscribeEvents();
        RefreshVisibility(true);
    }

    // 首次启动时补齐认证器引用并关闭正式构建中的调试启动面板。
    private void Start() {
        TryResolveAuthenticator();
        RefreshVisibility(true);
        DisableDevHudInBuild();

        if (panelRoot == null)
            Debug.LogWarning("[LoginPanel] 未配置 panelRoot，登录界面无法隐藏。");
    }

    // 每帧根据连接和本地玩家状态刷新界面可见性。
    private void Update() {
        RefreshVisibility(false);
    }

    // 失活时取消订阅。
    private void OnDisable() {
        NetworkClient.OnDisconnectedEvent -= OnClientDisconnected;
        UnsubscribeEvents();
    }

    // 销毁时移除按钮监听。
    private void OnDestroy() {
        NetworkClient.OnDisconnectedEvent -= OnClientDisconnected;
        if (loginButton != null)
            loginButton.onClick.RemoveListener(OnLoginClicked);
        if (registerButton != null)
            registerButton.onClick.RemoveListener(OnRegisterClicked);
    }

    // 按当前 NetworkManager 配置解析认证器。
    private void TryResolveAuthenticator() {
        if (authenticator != null)
            return;

        NetworkManager manager = NetworkManager.singleton;
        if (manager != null)
            authenticator = manager.authenticator as AccountAuthenticator;
    }

    // 订阅事件中心的登录与注册结果。
    private void SubscribeEvents() {
        EventCenter.Subscribe<LoginSucceededEvent>(OnLoginSucceeded);
        EventCenter.Subscribe<LoginFailedEvent>(OnLoginFailed);
        EventCenter.Subscribe<RegisterSucceededEvent>(OnRegisterSucceeded);
        EventCenter.Subscribe<RegisterFailedEvent>(OnRegisterFailed);
    }

    // 取消登录与注册结果订阅。
    private void UnsubscribeEvents() {
        EventCenter.Unsubscribe<LoginSucceededEvent>(OnLoginSucceeded);
        EventCenter.Unsubscribe<LoginFailedEvent>(OnLoginFailed);
        EventCenter.Unsubscribe<RegisterSucceededEvent>(OnRegisterSucceeded);
        EventCenter.Unsubscribe<RegisterFailedEvent>(OnRegisterFailed);
    }

    // 在登录阶段显示面板，进入对局或专用服务器时隐藏。
    private void RefreshVisibility(bool force) {
        bool dedicatedServer = NetworkServer.active && !NetworkClient.active;
        bool inGame = NetworkClient.localPlayer != null;
        bool shouldShow = !dedicatedServer && !inGame;

        if (panelRoot != null && (force || panelRoot.activeSelf != shouldShow))
            panelRoot.SetActive(shouldShow);

        // 从对局或断线回到登录界面时恢复输入状态。
        if (shouldShow && !wasVisible)
            ResetFormForEntry();

        wasVisible = shouldShow;
    }

    // 重置等待状态和密码输入，保留用户名方便重试。
    private void ResetFormForEntry() {
        waitingForResponse = false;
        SetButtonsInteractable(true);
        if (passwordInput != null)
            passwordInput.text = string.Empty;
    }

    // 登录按钮点击。
    private void OnLoginClicked() {
        Submit(false);
    }

    // 注册按钮点击。
    private void OnRegisterClicked() {
        Submit(true);
    }

    // 本地校验输入后发送登录或注册请求。
    private void Submit(bool register) {
        if (waitingForResponse)
            return;

        TryResolveAuthenticator();
        if (authenticator == null) {
            ShowStatus("客户端网络未就绪");
            return;
        }

        string username = usernameInput != null ? usernameInput.text : string.Empty;
        string password = passwordInput != null ? passwordInput.text : string.Empty;

        // 先在本地给出输入提示，服务端仍会再次校验。
        if (!AccountRules.IsValidUsername(username)) {
            ShowStatus("用户名需为 3–32 位字母、数字或下划线");
            return;
        }
        if (!AccountRules.IsValidPassword(password)) {
            ShowStatus("密码长度需为 8–64 位");
            return;
        }

        waitingForResponse = true;
        SetButtonsInteractable(false);
        ShowStatus(register ? "注册中…" : "登录中…");

        if (register)
            authenticator.RequestRegister(username, password);
        else
            authenticator.RequestLogin(username, password);
    }

    // 登录成功，等待本地玩家生成后面板自动隐藏。
    private void OnLoginSucceeded(LoginSucceededEvent evt) {
        waitingForResponse = false;
        ShowStatus("登录成功");
    }

    // 登录失败时恢复按钮并显示服务端提示。
    private void OnLoginFailed(LoginFailedEvent evt) {
        waitingForResponse = false;
        SetButtonsInteractable(true);
        if (passwordInput != null)
            passwordInput.text = string.Empty;
        ShowStatus(string.IsNullOrEmpty(evt.Message) ? "登录失败" : evt.Message);
    }

    // 注册成功后认证器会自动登录，按钮保持禁用。
    private void OnRegisterSucceeded(RegisterSucceededEvent evt) {
        ShowStatus("注册成功，正在登录…");
    }

    // 注册失败时恢复按钮并显示服务端提示。
    private void OnRegisterFailed(RegisterFailedEvent evt) {
        waitingForResponse = false;
        SetButtonsInteractable(true);
        ShowStatus(string.IsNullOrEmpty(evt.Message) ? "注册失败" : evt.Message);
    }

    // 连接断开时恢复可重试状态。
    private void OnClientDisconnected() {
        waitingForResponse = false;
        SetButtonsInteractable(true);
        if (passwordInput != null)
            passwordInput.text = string.Empty;
        ShowStatus("连接已断开");
    }

    // 更新状态提示文本。
    private void ShowStatus(string message) {
        if (statusText != null)
            statusText.text = message;
    }

    // 控制登录与注册按钮是否可点击。
    private void SetButtonsInteractable(bool interactable) {
        if (loginButton != null)
            loginButton.interactable = interactable;
        if (registerButton != null)
            registerButton.interactable = interactable;
    }

    // 正式构建中关闭 Mirror 自带调试面板，避免绕过登录直接启动连接。
    private static void DisableDevHudInBuild() {
#if !UNITY_EDITOR
        NetworkManagerHUD[] huds = FindObjectsByType<NetworkManagerHUD>(FindObjectsSortMode.None);
        foreach (NetworkManagerHUD hud in huds)
            hud.enabled = false;
#endif
    }
}
