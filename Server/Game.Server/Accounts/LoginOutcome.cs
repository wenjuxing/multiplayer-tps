// 表示一次登录校验的结果和匹配到的账号。
namespace FPSGame.Server.Accounts
{
    // 登录用例返回值，成功时携带账号记录，失败时账号为 null。
    public readonly struct LoginOutcome
    {
        // 登录结果码。
        public LoginResult Result { get; }

        // 登录成功时对应的账号；失败时为 null。
        public PlayerAccount? Account { get; }

        // 保存登录结果和可选账号。
        public LoginOutcome(LoginResult result, PlayerAccount? account = null)
        {
            Result = result;
            Account = account;
        }
    }
}
