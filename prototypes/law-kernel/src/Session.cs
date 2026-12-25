using System.Globalization;
using Microsoft.Data.Sqlite;

namespace LawKernel;

/// <summary>One serializable transaction on one store. It opens at the first access and rolls back unless committed.</summary>
internal sealed class Session(string directory, string store) : IDisposable
{
    private SqliteConnection? _connection;
    private SqliteTransaction? _transaction;
    private int _savepoints;

    public static void Create(string directory, string store)
    {
        using var connection = Open(directory, store);
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS state (name TEXT, key TEXT, value INTEGER NOT NULL, PRIMARY KEY (name, key)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS reply (key TEXT PRIMARY KEY, ok INTEGER NOT NULL, value TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS flow (id TEXT PRIMARY KEY, address TEXT NOT NULL, claims TEXT NOT NULL,
                input TEXT NOT NULL, owes TEXT NOT NULL, status TEXT NOT NULL, value TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS outbox (seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, sender TEXT NOT NULL,
                target TEXT NOT NULL, claims TEXT NOT NULL, input TEXT NOT NULL, owes TEXT NOT NULL, error TEXT);
            """;
        command.ExecuteNonQuery();
    }

    public static void Release(string directory, string store)
    {
        using var connection = Open(directory, store);
        SqliteConnection.ClearPool(connection);
    }

    private static SqliteConnection Open(string directory, string store)
    {
        var connection = new SqliteConnection($"Data Source={Path.Combine(directory, store + ".db")};Default Timeout=10");
        connection.Open();
        return connection;
    }

    public long Get(string state, string key) =>
        Scalar("SELECT value FROM state WHERE name = $0 AND key = $1", state, key) ?? 0;

    public long Sum(string state) => Scalar("SELECT SUM(value) FROM state WHERE name = $0", state) ?? 0;

    public void Add(string state, string key, long delta) => Run("""
        INSERT INTO state VALUES ($0, $1, $2)
        ON CONFLICT DO UPDATE
        SET value = value + excluded.value
        """, state, key, delta);

    public Reply? FindReply(string key)
    {
        using var reader = Command("SELECT ok, value FROM reply WHERE key = $0", key).ExecuteReader();
        return reader.Read() ? new Reply(reader.GetBoolean(0), reader.GetString(1)) : null;
    }

    public void StoreReply(string key, Reply reply) =>
        Run("INSERT INTO reply VALUES ($0, $1, $2)", key, reply.Ok ? 1 : 0, reply.Value);

    public void BeginFlow(string id, string address, string claims, string input, string owes) =>
        Run("INSERT INTO flow VALUES ($0, $1, $2, $3, $4, 'open', '') ON CONFLICT DO NOTHING", id, address, claims, input, owes);

    public (string Address, string Claims, string Input, string Owes, string Status, string Value) LoadFlow(string id)
    {
        // A plain read. The flow must not hold a write lock while it waits for reservations.
        using var connection = Open(directory, store);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT address, claims, input, owes, status, value FROM flow WHERE id = $0";
        command.Parameters.AddWithValue("$0", id);
        using var r = command.ExecuteReader();
        if (!r.Read()) throw new KeyNotFoundException($"Unknown flow '{id}'.");
        return (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5));
    }

    public IReadOnlyList<string> OpenFlows()
    {
        using var connection = Open(directory, store);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM flow WHERE status = 'open'";
        using var reader = command.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read()) ids.Add(reader.GetString(0));
        return ids;
    }

    public void EndFlow(string id, string status, string value) =>
        Run("UPDATE flow SET status = $1, value = $2 WHERE id = $0", id, status, value);

    public void Post(Message m) => Run(
        "INSERT INTO outbox (id, sender, target, claims, input, owes) VALUES ($0, $1, $2, $3, $4, $5)", m.Id, m.Sender, m.Target, m.Claims, m.Input, m.Owes);

    /// <summary>A plain read, oldest first. The relay must not hold a write lock while it delivers.</summary>
    public IReadOnlyList<Message> Messages()
    {
        using var connection = Open(directory, store);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, sender, target, claims, input, owes, error FROM outbox ORDER BY seq";
        using var r = command.ExecuteReader();
        var messages = new List<Message>();
        while (r.Read())
            messages.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6)));
        return messages;
    }

    public void DeleteMessage(string id) => Run("DELETE FROM outbox WHERE id = $0", id);

    public void SetError(string id, string error) => Run("UPDATE outbox SET error = $1 WHERE id = $0", id, error);

    public string Savepoint()
    {
        var name = $"s{_savepoints++}";
        Begin().Save(name);
        return name;
    }

    public void RollbackTo(string savepoint) => Begin().Rollback(savepoint);

    public void Commit()
    {
        _transaction?.Commit();
        Dispose();
    }

    public void Dispose()
    {
        _transaction?.Dispose();
        _connection?.Dispose();
        (_transaction, _connection) = (null, null);
    }

    private SqliteTransaction Begin()
    {
        _connection ??= Open(directory, store);
        return _transaction ??= _connection.BeginTransaction(deferred: false); // Takes the write lock now, so R2 holds.
    }

    private SqliteCommand Command(string sql, params object[] values)
    {
        var transaction = Begin();
        var command = _connection!.CreateCommand();
        (command.CommandText, command.Transaction) = (sql, transaction);
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue($"${i}", values[i]);
        return command;
    }

    private void Run(string sql, params object[] values)
    {
        using var command = Command(sql, values);
        command.ExecuteNonQuery();
    }

    private long? Scalar(string sql, params object[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteScalar() is { } v and not DBNull ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : null;
    }
}
