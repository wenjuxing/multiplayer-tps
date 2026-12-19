// 通过参数化 SQL 读写 player_account 表中的玩家账号。
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

namespace FPSGame.Server.Accounts
{
    // 账号表的持久化访问层，只负责存取并区分用户名重复与存储异常。
    public sealed class PlayerAccountRepository
    {
        // 单次数据库操作的超时时间，避免数据库不可用时请求长时间挂起。
        private const int CommandTimeoutSeconds = 5;

        // 按用户名查询账号的 SQL，只读取登录校验需要的列。
        private const string FindByUsernameSql =
            "SELECT id, username, password_hash, created_at FROM player_account WHERE username = @username LIMIT 1;";

        // 插入新账号的 SQL，created_at 由数据库默认值填充。
        private const string InsertAccountSql =
            "INSERT INTO player_account (username, password_hash) VALUES (@username, @passwordHash);";

        // 连接工厂，每次操作从连接池取用连接。
        private readonly MySqlConnectionFactory connectionFactory;

        // 保存连接工厂。
        public PlayerAccountRepository(MySqlConnectionFactory connectionFactory)
        {
            this.connectionFactory = connectionFactory;
        }

        // 按用户名读取账号；不存在时返回 null。
        public async Task<PlayerAccount?> FindByUsernameAsync(string username, CancellationToken cancellationToken)
        {
            // 打开连接并组装参数化查询。
            await using var connection = await connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var command = new MySqlCommand(FindByUsernameSql, connection)
            {
                CommandTimeout = CommandTimeoutSeconds
            };
            command.Parameters.AddWithValue("@username", username);

            // 读取查询结果，没有记录时返回 null。
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            // 按查询列顺序构造账号实体。
            return new PlayerAccount
            {
                Id = reader.GetInt64(0),
                Username = reader.GetString(1),
                PasswordHash = reader.GetString(2),
                CreatedAt = reader.GetDateTime(3)
            };
        }

        // 插入账号；用户名重复时返回 DuplicateUsername。
        public async Task<CreateAccountResult> TryCreateAsync(PlayerAccount account, CancellationToken cancellationToken)
        {
            // 打开连接并组装参数化插入，用户输入只作为参数值传递。
            await using var connection = await connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
            using var command = new MySqlCommand(InsertAccountSql, connection)
            {
                CommandTimeout = CommandTimeoutSeconds
            };
            command.Parameters.AddWithValue("@username", account.Username);
            command.Parameters.AddWithValue("@passwordHash", account.PasswordHash);

            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return CreateAccountResult.Created;
            }
            catch (MySqlException exception) when (exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                // 唯一键冲突是预期的重名结果，其他数据库错误继续抛出。
                return CreateAccountResult.DuplicateUsername;
            }
        }
    }
}
