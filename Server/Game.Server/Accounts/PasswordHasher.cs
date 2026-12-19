// 使用 BCrypt 计算和校验密码哈希。
using System.Threading.Tasks;

namespace FPSGame.Server.Accounts
{
    // BCrypt 密码哈希工具，工作因子与假哈希策略沿用旧账号体系。
    public sealed class PasswordHasher
    {
        // BCrypt 工作因子，数值越大计算越慢。
        private const int WorkFactor = 12;

        // 用于未知用户名的假哈希，避免通过耗时判断账号是否存在。
        private readonly string dummyHash;

        // 生成一次假哈希，后续复用它对齐校验耗时。
        public PasswordHasher()
        {
            dummyHash = BCrypt.Net.BCrypt.HashPassword("fpsgame-dummy-password", WorkFactor);
        }

        // 在线程池中计算密码哈希。
        public Task<string> HashAsync(string password)
        {
            return Task.Run(() => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor));
        }

        // 在线程池中校验密码。
        public Task<bool> VerifyAsync(string password, string passwordHash)
        {
            return Task.Run(() => BCrypt.Net.BCrypt.Verify(password, passwordHash));
        }

        // 对未知用户名执行一次假校验，保持与真实校验接近的耗时。
        public Task VerifyDummyAsync(string password)
        {
            return Task.Run(() =>
            {
                BCrypt.Net.BCrypt.Verify(password, dummyHash);
            });
        }
    }
}
