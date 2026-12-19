// 按连接串创建并打开 MySQL 连接。
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

namespace FPSGame.Server.Accounts
{
    // 从连接串创建数据库连接，每次账号操作按需打开连接。
    public sealed class MySqlConnectionFactory
    {
        // 访问数据库使用的连接串，不写入日志。
        private readonly string connectionString;

        // 保存连接串，后续每次操作按需打开连接。
        public MySqlConnectionFactory(string connectionString)
        {
            this.connectionString = connectionString;
        }

        // 创建并打开一个连接，失败时释放后继续抛出。
        public async Task<MySqlConnection> OpenAsync(CancellationToken cancellationToken)
        {
            var connection = new MySqlConnection(connectionString);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                // 打开失败时释放未进入连接池的连接，再把异常交给调用方。
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
    }
}
