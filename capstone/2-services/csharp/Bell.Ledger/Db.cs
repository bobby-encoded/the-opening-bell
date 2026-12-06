using Npgsql;

namespace Bell.Ledger;

// The ledger service's own database. No other service connects to it.
sealed class Db(IConfiguration configuration)
{
    public const string Schema = """
        DROP TABLE IF EXISTS inbox, ledger, known_accounts;
        CREATE TABLE known_accounts (account text PRIMARY KEY);
        -- Entries are only ever added. The application has no code that updates or deletes one (chapter 12).
        CREATE TABLE ledger (entry_id bigserial PRIMARY KEY, txn text NOT NULL, account text NOT NULL,
                             asset text NOT NULL, amount bigint NOT NULL);
        CREATE TABLE inbox  (exec_id text PRIMARY KEY);
        INSERT INTO known_accounts VALUES ('TB-1001'), ('TB-2002');
        INSERT INTO ledger (txn, account, asset, amount) VALUES
          ('opening', 'TB-1001', 'CAD', 200000), ('opening', 'street', 'CAD', -200000),
          ('opening', 'TB-2002', 'CAD', 2000000), ('opening', 'street', 'CAD', -2000000),
          ('opening', 'TB-2002', 'LDLM', 200), ('opening', 'street', 'LDLM', -200);
        """;

    readonly NpgsqlDataSource source = NpgsqlDataSource.Create(configuration.GetConnectionString("ledgerdb")!);

    public ValueTask<NpgsqlConnection> Open() => source.OpenConnectionAsync();

    public static NpgsqlCommand Sql(NpgsqlConnection db, string sql, params object[] args)
    {
        var command = new NpgsqlCommand(sql, db);
        foreach (var arg in args) command.Parameters.AddWithValue(arg);
        return command;
    }

    public static Task<object?> Scalar(NpgsqlConnection db, string sql, params object[] args) =>
        Sql(db, sql, args).ExecuteScalarAsync();

    public static Task<int> Run(NpgsqlConnection db, string sql, params object[] args) =>
        Sql(db, sql, args).ExecuteNonQueryAsync();
}
