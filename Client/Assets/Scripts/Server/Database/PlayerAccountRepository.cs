// 通过 Dapper 读写 player_account 表中的玩家账号。
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;

internal sealed class PlayerAccountRepository {
    // 单次数据库操作的超时时间，避免数据库不可用时请求长时间挂起。
    private const int CommandTimeoutSeconds = 5;

    // 查询账号时显式读取的列，别名与实体属性保持一致。
    private const string AccountColumns = "id, username, password_hash AS PasswordHash, created_at AS CreatedAt";

    // 连接工厂，每次操作从连接池取用连接。
    private readonly MySqlConnectionFactory connectionFactory;

    // 保存连接工厂。
    internal PlayerAccountRepository(MySqlConnectionFactory connectionFactory) {
        this.connectionFactory = connectionFactory;
    }

    // 按用户名读取账号；不存在时返回 null。
    internal async Task<PlayerAccount> FindByUsernameAsync(string username, CancellationToken cancellationToken) {
        //SQL查询语句
        const string sql = "SELECT " + AccountColumns + " FROM player_account WHERE username = @username LIMIT 1;";
        
        //使用using相当于try-finally，变量离开作用域自动释放连接
        //连接释放到MySQLConnector连接池
        await using MySqlConnection connection = await connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        //
        return await connection.QuerySingleOrDefaultAsync<PlayerAccount>(
            new CommandDefinition(sql, new { username }, cancellationToken: cancellationToken, commandTimeout: CommandTimeoutSeconds)
        ).ConfigureAwait(false);
    }

    // 插入账号；用户名重复时返回 DuplicateUsername。
    internal async Task<CreateAccountResult> TryCreateAsync(PlayerAccount account, CancellationToken cancellationToken) {
        // created_at 由数据库默认值填充，last_login_at 由后续登录流程维护。
        const string sql = "INSERT INTO player_account (username, password_hash) VALUES (@Username, @PasswordHash);";

        await using MySqlConnection connection = await connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        try {
            await connection.ExecuteAsync(
                new CommandDefinition(sql, new { account.Username, account.PasswordHash },
                    cancellationToken: cancellationToken, commandTimeout: CommandTimeoutSeconds)
            ).ConfigureAwait(false);
            return CreateAccountResult.Created;
        } catch (MySqlException exception) when (exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry) {
            // 唯一键冲突是预期的重名结果，其他数据库错误继续抛出。
            return CreateAccountResult.DuplicateUsername;
        }
    }
}
