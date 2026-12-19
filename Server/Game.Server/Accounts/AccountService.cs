// 编排账号注册与登录用例，不依赖 Unity 或网络框架。
using System;
using System.Threading;
using System.Threading.Tasks;
using FPSGame.Shared.Auth;

namespace FPSGame.Server.Accounts
{
    // 账号业务服务，负责输入校验、失败锁定、密码校验与存储异常降级。
    public sealed class AccountService
    {
        // 账号持久化仓储。
        private readonly PlayerAccountRepository repository;

        // 密码哈希工具。
        private readonly PasswordHasher passwordHasher;

        // 用户名失败锁定。
        private readonly LoginAttemptLimiter attemptLimiter;

        // 存储故障上报入口，由初始化方传入并负责记录一次错误。
        private readonly Action<Exception> reportStorageError;

        // 保存账号服务依赖。
        public AccountService(PlayerAccountRepository repository, PasswordHasher passwordHasher,
            LoginAttemptLimiter attemptLimiter, Action<Exception> reportStorageError)
        {
            this.repository = repository;
            this.passwordHasher = passwordHasher;
            this.attemptLimiter = attemptLimiter;
            this.reportStorageError = reportStorageError;
        }

        // 校验用户名密码并返回登录结果。
        public async Task<LoginOutcome> LoginAsync(string username, string password, CancellationToken cancellationToken)
        {
            // 统一用户名格式并校验输入，非法输入不访问存储也不计入失败次数。
            var normalized = AccountRules.NormalizeUsername(username);
            if (!AccountRules.IsValidUsername(normalized) || !AccountRules.IsValidPassword(password))
            {
                return new LoginOutcome(LoginResult.InvalidInput);
            }

            // 锁定期内不访问数据库。
            if (attemptLimiter.IsLocked(normalized))
            {
                return new LoginOutcome(LoginResult.Locked);
            }

            try
            {
                // 按规范化用户名查询账号。
                var account = await repository.FindByUsernameAsync(normalized, cancellationToken).ConfigureAwait(false);

                // 账号不存在时也执行一次假哈希校验，避免通过耗时判断账号是否存在。
                if (account == null)
                {
                    await passwordHasher.VerifyDummyAsync(password).ConfigureAwait(false);
                    attemptLimiter.RecordFailure(normalized);
                    return new LoginOutcome(LoginResult.InvalidCredentials);
                }

                // 校验密码哈希，不匹配时记录一次失败。
                var matches = await passwordHasher.VerifyAsync(password, account.PasswordHash).ConfigureAwait(false);
                if (!matches)
                {
                    attemptLimiter.RecordFailure(normalized);
                    return new LoginOutcome(LoginResult.InvalidCredentials);
                }

                // 登录成功后清除该用户名的失败窗口。
                attemptLimiter.RecordSuccess(normalized);
                return new LoginOutcome(LoginResult.Success, account);
            }
            catch (OperationCanceledException)
            {
                // 连接断开或服务端停止时由调用方结束请求。
                throw;
            }
            catch (Exception exception)
            {
                // 存储异常交给初始化方记录一次，后续请求仍可继续尝试。
                reportStorageError?.Invoke(exception);
                return new LoginOutcome(LoginResult.ServiceUnavailable);
            }
        }

        // 校验输入并创建账号。
        public async Task<RegisterResult> RegisterAsync(string username, string password, CancellationToken cancellationToken)
        {
            // 统一用户名格式并校验输入。
            var normalized = AccountRules.NormalizeUsername(username);
            if (!AccountRules.IsValidUsername(normalized) || !AccountRules.IsValidPassword(password))
            {
                return RegisterResult.InvalidInput;
            }

            try
            {
                // 先哈希密码再写入账号，用户名重复由仓储返回明确结果。
                var passwordHash = await passwordHasher.HashAsync(password).ConfigureAwait(false);
                var result = await repository.TryCreateAsync(new PlayerAccount
                {
                    Username = normalized,
                    PasswordHash = passwordHash
                }, cancellationToken).ConfigureAwait(false);

                return result == CreateAccountResult.Created ? RegisterResult.Success : RegisterResult.UsernameTaken;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                reportStorageError?.Invoke(exception);
                return RegisterResult.ServiceUnavailable;
            }
        }
    }
}
