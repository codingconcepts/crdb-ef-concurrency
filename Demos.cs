using CrdbEfConcurrency.Models;
using CrdbEfConcurrency.Plumbing;
using Microsoft.EntityFrameworkCore;

namespace CrdbEfConcurrency;

public static class Demos
{
    public static async Task XminAsync()
    {
        Section("DEMO 1: UseXminAsConcurrencyToken() - the thing that breaks");

        await using var ctx = new XminContext();
        ctx.Products.Add(new XminProduct { Id = 1, Name = "widget", Price = 9.99m });

        try
        {
            await ctx.SaveChangesAsync();
            Console.WriteLine("  UNEXPECTED: insert succeeded");
            Results.Record("xmin fails loudly (42703)", false);
        }
        catch (Exception ex)
        {
            var pg = Pg.Unwrap(ex);
            Console.WriteLine($"Threw {ex.GetType().Name}");
            Console.WriteLine($"SQLSTATE {pg?.SqlState}: {pg?.MessageText}");
            Console.WriteLine("\t-> Fails on first write. Not silent, no lost-update window.");
            Results.Record("xmin fails loudly (42703)", pg?.SqlState == "42703");
        }
    }

    public static async Task TriggerAsync()
    {
        Section("DEMO 2 (Option A): int version bumped by a CockroachDB trigger");
        await ExpectConflictAsync<TriggerContext, TriggerProduct>(
            seed: () => new TriggerProduct { Id = 1, Name = "widget", Price = 9.99m },
            mutate: (p, price) => p.Price = price,
            describe: p => $"Version={p.Version}",
            label: "Option A (trigger int version)");
    }

    public static async Task OnUpdateNowAsync()
    {
        Section("DEMO 3 (Option B): TIMESTAMPTZ with ON UPDATE now() - no trigger");
        await ExpectConflictAsync<TouchContext, TouchProduct>(
            seed: () => new TouchProduct { Id = 1, Name = "widget", Price = 9.99m },
            mutate: (p, price) => p.Price = price,
            describe: p => $"UpdatedAt={p.UpdatedAt:HH:mm:ss.ffffff}",
            label: "Option B (ON UPDATE now())");
    }

    public static async Task AppManagedAsync()
    {
        Section("DEMO 4 (Option C): plain int, incremented in SaveChanges override");
        await ExpectConflictAsync<AppManagedContext, AppProduct>(
            seed: () => new AppProduct { Id = 1, Name = "widget", Price = 9.99m, Version = 1 },
            mutate: (p, price) => p.Price = price,
            describe: p => $"Version={p.Version}",
            label: "Option C (app-managed int)");
    }

    public static async Task SerializableRetryAsync()
    {
        Section("DEMO 5a: what isolation level does an EF transaction actually get?");

        await using (var probe = new PlainContext())
        {
            await using var tx = await probe.Database.BeginTransactionAsync();
            var lvl = await Pg.ScalarAsync(probe, "SHOW transaction_isolation");
            Console.WriteLine($"BeginTransactionAsync() -> {lvl}");
            await tx.RollbackAsync();
        }

        await using (var probe = new PlainContext())
        {
            await using var tx = await probe.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var lvl = await Pg.ScalarAsync(probe, "SHOW transaction_isolation");
            Console.WriteLine($"BeginTransactionAsync(Serializable) -> {lvl}");
            await tx.RollbackAsync();
        }

        await using (var probe = new PlainContext())
        {
            var lvl = await Pg.ScalarAsync(probe, "SHOW default_transaction_isolation");
            Console.WriteLine($"server default_transaction_isolation -> {lvl}");
        }

        await RaceOnAsync(System.Data.IsolationLevel.Unspecified, "5b: EF default transaction", expectLost: true);
        await RaceOnAsync(System.Data.IsolationLevel.Serializable, "5c: explicit Serializable", expectLost: false);
    }

    // The core test: two contexts load the same row, both write. Second must lose.
    private static async Task ExpectConflictAsync<TCtx, TEntity>(
        Func<TEntity> seed,
        Action<TEntity, decimal> mutate,
        Func<TEntity, string> describe,
        string label)
        where TCtx : DbContext, new()
        where TEntity : class
    {
        await using (var setup = new TCtx())
        {
            setup.Set<TEntity>().Add(seed());
            await setup.SaveChangesAsync();
        }

        await using var ctxA = new TCtx();
        await using var ctxB = new TCtx();

        var rowA = await ctxA.Set<TEntity>().SingleAsync();
        var rowB = await ctxB.Set<TEntity>().SingleAsync();
        Console.WriteLine($"both sessions loaded row: {describe(rowA)}");

        mutate(rowA, 11.99m);
        Db.ShowSql = true;
        try
        {
            await ctxA.SaveChangesAsync();
        }
        finally
        {
            Db.ShowSql = false;
        }
        Console.WriteLine($"session A committed -> {describe(rowA)}");

        mutate(rowB, 99.99m);
        try
        {
            await ctxB.SaveChangesAsync();
            Console.WriteLine("UNEXPECTED: session B also committed - LOST UPDATE");
            Results.Record(label, false);
        }
        catch (DbUpdateConcurrencyException)
        {
            Console.WriteLine("session B threw DbUpdateConcurrencyException (correct)");
            await using var verify = new TCtx();
            var final = await verify.Set<TEntity>().SingleAsync();
            Console.WriteLine($"final row: {describe(final)}");
            Results.Record(label, true);
        }
    }

    private static async Task RaceOnAsync(System.Data.IsolationLevel level, string label, bool expectLost)
    {
        Section($"DEMO {label} - read-modify-write race, no concurrency token");

        // Deliberately a table with NO concurrency token. On a tokened table the token
        // check wins the race first and you get DbUpdateConcurrencyException instead,
        // which hides the 40001 this demo is about.
        var id = level == System.Data.IsolationLevel.Serializable ? 3 : 2;

        await using (var setup = new PlainContext())
        {
            setup.Products.Add(new PlainProduct { Id = id, Name = "gizmo", Price = 100m });
            await setup.SaveChangesAsync();
        }

        var retries = 0;

        // Session 1: read, pause, then write inside ONE transaction.
        // Session 2 slips a write in during the pause.
        var slow = Task.Run(async () =>
        {
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                await using var ctx = new PlainContext();
                await using var tx = level == System.Data.IsolationLevel.Unspecified
                    ? await ctx.Database.BeginTransactionAsync()
                    : await ctx.Database.BeginTransactionAsync(level);
                try
                {
                    var p = await ctx.Products.SingleAsync(x => x.Id == id);
                    if (attempt == 1) await Task.Delay(2000);
                    p.Price += 10m;
                    await ctx.SaveChangesAsync();
                    await tx.CommitAsync();
                    Console.WriteLine($"session 1 committed on attempt {attempt} -> Price={p.Price}");
                    return;
                }
                catch (Exception ex) when (Pg.Unwrap(ex)?.SqlState == "40001")
                {
                    retries++;
                    Console.WriteLine($"session 1 attempt {attempt}: SQLSTATE 40001 -> retrying");
                    await tx.RollbackAsync();
                    await Task.Delay(50 * attempt);
                }
            }
            Console.WriteLine("session 1 exhausted retries");
        });

        var fast = Task.Run(async () =>
        {
            await Task.Delay(700);
            await using var ctx = new PlainContext();
            var p = await ctx.Products.SingleAsync(x => x.Id == id);
            p.Price += 1000m;
            await ctx.SaveChangesAsync();
            Console.WriteLine($"session 2 committed -> Price={p.Price}");
        });

        await Task.WhenAll(slow, fast);

        await using var final = new PlainContext();
        var row = await final.Products.SingleAsync(x => x.Id == id);
        var lost = row.Price != 1110m;
        Console.WriteLine($"final Price={row.Price} - expected 1110 if both writes survived");
        Console.WriteLine($"40001 retries observed: {retries}");
        Console.WriteLine(lost
            ? "\t-> LOST UPDATE: session 2's +1000 was silently clobbered"
            : "\t-> no lost update");
        Results.Record($"{label} -> {(lost ? "LOST UPDATE" : "safe")}{(expectLost ? " (expected)" : "")}", lost == expectLost);
    }

    private static void Section(string title)
    {
        var line = new string('=', title.Length);
        Console.WriteLine($"\n{title}\n{line}");
    }
}
