// 表示一次登录校验的结果和匹配到的账号。
internal readonly struct LoginOutcome {
    // 登录结果码。
    internal LoginResult Result { get; }

    // 登录成功时对应的账号；失败时为 null。
    internal PlayerAccount Account { get; }

    // 保存登录结果和可选账号。
    internal LoginOutcome(LoginResult result, PlayerAccount account = null) {
        Result = result;
        Account = account;
    }
}
