using Npgsql;
namespace ProductionApp.Common;
public sealed record AuthenticatedUser(int Id, string Login, string FullName, string DatabaseRole);
public sealed record MenuEntry(int Id, int? ParentId, string Name, string DllName, string FunctionName,
    int SortOrder, bool CanRead, bool CanWrite, bool CanEdit, bool CanDelete);

// Каждая учётная запись приложения подключается под своей существующей ролью PostgreSQL.
public sealed class DatabaseService
{
    private static readonly IReadOnlyDictionary<string, string> Roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["director"] = "director_user", ["technologist"] = "technologist_user",
        ["dispatcher"] = "dispatcher_user", ["storekeeper"] = "storekeeper_user",
        ["workshop_head"] = "workshop_head_user"
    };
    private string connectionString;
    private readonly string applicationLogin;

    public DatabaseService(string applicationLogin, string password)
    {
        this.applicationLogin = applicationLogin;
        if (!Roles.TryGetValue(applicationLogin, out string? databaseRole))
            throw new InvalidOperationException("Неизвестный логин пользователя.");
        connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = "localhost", Port = 5432, Database = "production_db",
            Username = databaseRole, Password = password, Timeout = 5, CommandTimeout = 10,
            ApplicationName = "ProductionApp"
        }.ConnectionString;
    }

    // DLL модулей используют это подключение; каждый вызов должен закрыть его через await using.
    public async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new NpgsqlConnection(connectionString);
        try { await connection.OpenAsync(cancellationToken); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    // Обычная роль PostgreSQL вправе менять только собственный пароль.
    public async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        if (string.IsNullOrEmpty(currentPassword)) throw new ArgumentException("Введите текущий пароль.");
        if (newPassword.Length < 6 || newPassword.Any(char.IsControl))
            throw new ArgumentException("Новый пароль должен содержать не менее 6 символов без управляющих знаков.");
        if (System.Text.Encoding.UTF8.GetByteCount(newPassword) > 72)
            throw new ArgumentException("Пароль слишком длинный. Используйте более короткий пароль.");
        if (currentPassword == newPassword) throw new ArgumentException("Новый пароль должен отличаться от текущего.");
        var check = new NpgsqlConnectionStringBuilder(connectionString) { Password = currentPassword, Pooling = false };
        // Обязательно новое физическое соединение: пул не должен обойти проверку текущего пароля.
        await using var connection = new NpgsqlConnection(check.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // Роль может обновить только собственный хеш. SELECT к password_hash не выдаётся.
        const string hashSql = """
            UPDATE public.users SET password_hash = public.crypt(@password, public.gen_salt('bf', 10))
            WHERE login = @login AND is_active
              AND pg_catalog.pg_has_role(session_user, db_role::name, 'MEMBER')
            """;
        await using (var hash = new NpgsqlCommand(hashSql, connection, transaction))
        {
            hash.Parameters.AddWithValue("password", newPassword);
            hash.Parameters.AddWithValue("login", applicationLogin);
            if (await hash.ExecuteNonQueryAsync() != 1)
                throw new ArgumentException("Активная учётная запись не найдена или нет права обновить свой пароль.");
        }
        string verifier = PasswordVerifier.Create(newPassword);
        // DDL не принимает параметр PASSWORD. Здесь только созданная программой строка SCRAM
        // из фиксированного алфавита; пользовательский текст и имя роли в SQL не подставляются.
        await using var command = new NpgsqlCommand($"ALTER ROLE CURRENT_USER WITH PASSWORD '{verifier}'", connection, transaction);
        await command.ExecuteNonQueryAsync();
        // Либо сохраняются оба значения пароля, либо PostgreSQL откатывает оба изменения.
        await transaction.CommitAsync();
        using var oldPool = new NpgsqlConnection(connectionString);
        connectionString = new NpgsqlConnectionStringBuilder(connectionString) { Password = newPassword }.ConnectionString;
        NpgsqlConnection.ClearPool(oldPool);
    }

    public async Task<AuthenticatedUser?> AuthenticateAsync(string login)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        // Проверяем активную запись и членство учётной записи в групповой роли.
        const string sql = """
            SELECT u.id, u.login, u.full_name, u.db_role
            FROM users u
            WHERE u.login = @login AND u.is_active = TRUE
              AND pg_has_role(session_user, u.db_role::name, 'MEMBER')
            LIMIT 1
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("login", login);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new AuthenticatedUser(reader.GetInt32(0), reader.GetString(1),
            reader.IsDBNull(2) ? reader.GetString(1) : reader.GetString(2), reader.GetString(3));
    }

    public async Task<List<MenuEntry>> GetMenuAsync(int userId, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        const string sql = """
            SELECT m.id, m.parent_id, m.name, m.dll_name, m.function_name, m.sort_order,
                   p.can_read, p.can_write, p.can_edit, p.can_delete
            FROM menu_items m JOIN user_permissions p ON p.menu_item_id = m.id
            WHERE p.user_id = @userId AND p.can_read = TRUE
            ORDER BY m.sort_order, m.id
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("userId", userId);
        var result = new List<MenuEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new MenuEntry(reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.GetString(2), reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                reader.IsDBNull(4) ? string.Empty : reader.GetString(4), reader.GetInt32(5),
                reader.GetBoolean(6), reader.GetBoolean(7), reader.GetBoolean(8), reader.GetBoolean(9)));
        return result;
    }
}
