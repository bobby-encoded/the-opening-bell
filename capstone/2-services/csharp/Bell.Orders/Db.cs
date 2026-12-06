using System.Globalization;
using Npgsql;

namespace Bell.Orders;

// The order service's own database. No other service connects to it.
sealed class Db(IConfiguration configuration)
{
    public const string Schema = """
        DROP TABLE IF EXISTS order_events, inbox, outbox, orders, positions, accounts, symbols;
        DROP SEQUENCE IF EXISTS order_ids;
        CREATE SEQUENCE order_ids START 88201;
        CREATE TABLE symbols   (symbol text PRIMARY KEY, status text NOT NULL);
        CREATE TABLE accounts  (account_id text PRIMARY KEY, owner text NOT NULL,
                                cash_cents bigint NOT NULL, reserved_cents bigint NOT NULL DEFAULT 0,
                                CHECK (reserved_cents >= 0 AND reserved_cents <= cash_cents));
        CREATE TABLE positions (account_id text REFERENCES accounts, symbol text REFERENCES symbols,
                                qty int NOT NULL, reserved_qty int NOT NULL DEFAULT 0,
                                PRIMARY KEY (account_id, symbol), CHECK (reserved_qty >= 0 AND reserved_qty <= qty));
        CREATE TABLE orders    (order_id int PRIMARY KEY, account_id text NOT NULL REFERENCES accounts,
                                client_order_id text NOT NULL, side text NOT NULL, symbol text NOT NULL REFERENCES symbols,
                                qty int NOT NULL, limit_cents int NOT NULL, status text NOT NULL,
                                filled_qty int NOT NULL DEFAULT 0, answer text NOT NULL DEFAULT '',
                                UNIQUE (account_id, client_order_id));
        -- Messages this service has decided to send. Written in the same transaction as the order (chapter 9).
        CREATE TABLE outbox    (message_id bigserial PRIMARY KEY, partition text NOT NULL, body text NOT NULL,
                                published_at timestamptz);
        -- Reports this service has already applied. The primary key is what makes a repeat harmless (chapter 6).
        CREATE TABLE inbox     (exec_id text PRIMARY KEY);
        CREATE TABLE order_events (event_id bigserial PRIMARY KEY, order_id int NOT NULL, line text NOT NULL);
        INSERT INTO symbols VALUES ('LDLM', 'trading'), ('XNAM', 'trading'), ('KTWK', 'halted');
        INSERT INTO accounts (account_id, owner, cash_cents) VALUES ('TB-1001', 'maya', 200000), ('TB-2002', 'leo', 2000000);
        INSERT INTO positions (account_id, symbol, qty) VALUES ('TB-1001', 'LDLM', 0), ('TB-2002', 'LDLM', 200);
        """;

    readonly NpgsqlDataSource source = NpgsqlDataSource.Create(configuration.GetConnectionString("ordersdb")!);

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

    public static string Money(long cents) =>
        "$" + (cents / 100).ToString("N0", CultureInfo.InvariantCulture) + "." + (cents % 100).ToString("D2");
}
