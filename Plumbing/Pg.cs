using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace CrdbEfConcurrency.Plumbing;

public static class Pg
{
    public static async Task ExecAsync(NpgsqlConnection c, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<string> ScalarAsync(DbContext ctx, string sql)
    {
        var conn = ctx.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = ctx.Database.CurrentTransaction?.GetDbTransaction();
        return (await cmd.ExecuteScalarAsync())?.ToString() ?? "?";
    }

    // PostgresException arrives wrapped in DbUpdateException, so walk the inner chain.
    public static PostgresException? Unwrap(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is PostgresException pg) return pg;
            ex = ex.InnerException;
        }
        return null;
    }
}
