using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrdbEfConcurrency.Plumbing;

public static class Db
{
    public static string Conn { get; set; } = "";
    public static bool ShowSql { get; set; }

    // Prints only the SQL EF actually sent, and only while ShowSql is on,
    // so the interesting UPDATE is visible without drowning the output.
    public static void Configure(DbContextOptionsBuilder b) =>
        b.UseNpgsql(Conn)
         .LogTo(msg =>
         {
             if (!ShowSql || !msg.Contains("Executed DbCommand", StringComparison.Ordinal)) return;
             var sql = string.Join(' ', msg.Split('\n')
                     .SkipWhile(l => !l.TrimStart().StartsWith("UPDATE", StringComparison.Ordinal)
                                  && !l.TrimStart().StartsWith("INSERT", StringComparison.Ordinal))
                     .Select(l => l.Trim()))
                 .Trim();
             if (sql.Length > 0) Console.WriteLine($"  SQL: {sql}");
         }, LogLevel.Information);
}
