// 按连接串创建并打开 MySQL 连接。
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

internal sealed class MySqlConnectionFactory {
    // 访问数据库使用的连接串。
    private readonly string connectionString;

    // 保存连接串，后续每次操作按需打开连接。
    internal MySqlConnectionFactory(string connectionString) {
        this.connectionString = connectionString;
    }

    // 创建并打开一个连接，失败时释放后继续抛出。
    internal async Task<MySqlConnection> OpenAsync(CancellationToken cancellationToken) {
        MySqlConnection connection = new MySqlConnection(connectionString);
        try {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        } catch {
            // 打开失败时释放未进入连接池的连接，再把异常交给调用方。
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
