using CrdbEfConcurrency.Plumbing;
using Npgsql;

namespace CrdbEfConcurrency;

public static class DbSchema
{
    public static async Task CreateAsync(string adminConn)
    {
        await using (var admin = new NpgsqlConnection(adminConn))
        {
            await admin.OpenAsync();
            await Pg.ExecAsync(admin, "DROP DATABASE IF EXISTS app CASCADE");
            await Pg.ExecAsync(admin, "CREATE DATABASE app");
        }

        await using var c = new NpgsqlConnection(Db.Conn);
        await c.OpenAsync();

        await Pg.ExecAsync(c, "CREATE TABLE xmin_product (id INT PRIMARY KEY, name STRING, price DECIMAL)");

        // Option A: version maintained server-side by a trigger.
        // CockroachDB requires (OLD).col parens - bare OLD.col raises 42P01.
        await Pg.ExecAsync(c, "CREATE TABLE trigger_product (id INT PRIMARY KEY, name STRING, price DECIMAL, version INT NOT NULL DEFAULT 1)");
        await Pg.ExecAsync(c, """
            CREATE FUNCTION bump_version() RETURNS TRIGGER AS $$
            BEGIN NEW.version := (OLD).version + 1; RETURN NEW; END;
            $$ LANGUAGE PLpgSQL
            """);
        await Pg.ExecAsync(c, "CREATE TRIGGER trg_bump BEFORE UPDATE ON trigger_product FOR EACH ROW EXECUTE FUNCTION bump_version()");

        // Option B: no trigger, native ON UPDATE expression.
        await Pg.ExecAsync(c, "CREATE TABLE touch_product (id INT PRIMARY KEY, name STRING, price DECIMAL, updated_at TIMESTAMPTZ NOT NULL DEFAULT now() ON UPDATE now())");

        // Option C: plain column, application owns the increment.
        await Pg.ExecAsync(c, "CREATE TABLE app_product (id INT PRIMARY KEY, name STRING, price DECIMAL, version INT NOT NULL DEFAULT 1)");

        // No token at all - used to isolate the SERIALIZABLE 40001 path.
        await Pg.ExecAsync(c, "CREATE TABLE plain_product (id INT PRIMARY KEY, name STRING, price DECIMAL)");

        Console.WriteLine("schema ready");
    }
}
