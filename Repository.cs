using Microsoft.Data.Sqlite;
using Row = System.Collections.Generic.Dictionary<string, object?>;

sealed class Repository : IDisposable
{
    readonly SqliteConnection db;
    public Repository()
    {
        db = new(new SqliteConnectionStringBuilder {
            DataSource = Environment.GetEnvironmentVariable("BUDGET_DB") ?? "budget.db",
            ForeignKeys = true
        }.ToString());
        db.Open();
    }

    public void Dispose() => db.Dispose();
    SqliteTransaction? transaction;
    public SqliteTransaction Begin() => transaction = db.BeginTransaction();

    SqliteCommand Command(string sql, object?[] values)
    {
        var cmd = db.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = sql;
        for (int i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue($"@p{i}", values[i] ?? DBNull.Value);
        return cmd;
    }

    public void Execute(string sql, params object?[] values)
    {
        using var cmd = Command(sql, values);
        cmd.ExecuteNonQuery();
    }

    public List<Row> Query(string sql, params object?[] values)
    {
        using var cmd = Command(sql, values);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Row>();
        while (reader.Read())
        {
            var row = new Row();
            for (int i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }

    public Row One(string sql, params object?[] values) =>
        Query(sql, values).FirstOrDefault() ?? throw new Problem(404, "Запись не найдена");

    // Имена таблиц задаются только константами сервиса.
    public Row Get(string table, long owner, long id) =>
        One($"SELECT * FROM {table} WHERE owner=@p0 AND id=@p1", owner, id);

    public long LastId() => (long)One("SELECT last_insert_rowid() AS id")["id"]!;
}

