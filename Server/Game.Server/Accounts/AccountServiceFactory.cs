// 按环境变量创建服务端账号服务，并在配置缺失或初始化失败时降级。
using System;
using Fantasy;

namespace FPSGame.Server.Accounts
{
    // 账号服务启动工厂，只读取 FPSGAME_MYSQL 连接串。
    public static class AccountServiceFactory
    {
        // 数据库连接串环境变量名。
        private const string ConnectionVariable = "FPSGAME_MYSQL";

        // 读取环境变量并创建账号服务；配置缺失或初始化失败时返回 null。
        public static AccountService? CreateFromEnvironment()
        {
            // 只读取 FPSGAME_MYSQL，空白值视为未配置。
            var connectionString = Environment.GetEnvironmentVariable(ConnectionVariable);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                Log.Warning($"[Login] 未配置环境变量 {ConnectionVariable}，登录将返回服务暂不可用");
                return null;
            }

            // 只记录连接串来源，不输出连接串内容。
            Log.Info($"[Login] 数据库连接串来源: 环境变量 {ConnectionVariable}");

            try
            {
                // 组装仓储、哈希工具与限流器，存储异常统一记录一次。
                var connectionFactory = new MySqlConnectionFactory(connectionString.Trim());
                var repository = new PlayerAccountRepository(connectionFactory);
                var passwordHasher = new PasswordHasher();
                var attemptLimiter = new LoginAttemptLimiter();
                return new AccountService(repository, passwordHasher, attemptLimiter,
                    exception => Log.Error($"[Login] 账号存储失败\n{exception}"));
            }
            catch (Exception exception)
            {
                // 初始化失败时保持服务端运行，让登录明确返回服务暂不可用。
                Log.Error($"[Login] 账号服务初始化失败\n{exception}");
                return null;
            }
        }
    }
}
