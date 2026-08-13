using CrdbEfConcurrency.Plumbing;
using Npgsql;

namespace CrdbEfConcurrency;

public static class Program
{
    private const string Usage = """
        usage: dotnet run -- --conn "<connection string>"

        example:
          dotnet run -- --conn "Host=localhost;Port=26257;Username=root;SSL Mode=Disable"
        """;

    public static async Task<int> Main(string[] args)
    {
        var baseConn = args.SkipWhile(a => a is not ("--conn" or "-c")).Skip(1).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(baseConn))
        {
            Console.Error.WriteLine($"error: --conn is required.\n\n{Usage}");
            return 2;
        }

        // Any Database= in the supplied string is ignored; the demo owns both databases.
        string appConn, adminConn;
        try
        {
            appConn = WithDatabase(baseConn, "app");
            adminConn = WithDatabase(baseConn, "defaultdb");
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"error: --conn is not a valid connection string: {ex.Message}\n\n{Usage}");
            return 2;
        }

        Db.Conn = appConn;
        await DbSchema.CreateAsync(adminConn);

        await Demos.XminAsync();
        await Demos.TriggerAsync();
        await Demos.OnUpdateNowAsync();
        await Demos.AppManagedAsync();
        await Demos.SerializableRetryAsync();

        return Results.PrintSummary() ? 0 : 1;
    }

    private static string WithDatabase(string conn, string db) =>
        new NpgsqlConnectionStringBuilder(conn) { Database = db, IncludeErrorDetail = true }.ConnectionString;
}
