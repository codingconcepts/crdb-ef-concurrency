# EF Core optimistic concurrency on CockroachDB

Runnable example of what happens to EF Core's concurrency checking when you move from PostgreSQL (`xmin`) or SQL Server (`rowversion`) to CockroachDB, and which replacement strategies actually work.

Testing using:

* CockroachDB (v26.2.3)
* .NET (10.0.400)
* Npgsql.EntityFrameworkCore.PostgreSQL (10.0.3)

### Run

Start CockroachDB

```sh
cockroach demo --insecure --no-example-database
```

Run the app (needs the .NET 10 SDK). `--conn` is required.

```sh
dotnet run -- --conn "Host=localhost;Port=26257;Username=root;SSL Mode=Disable"
```

Any `Database=` in the supplied string is ignored - the demo owns both `defaultdb` (bootstrap) and `app` (the schema under test).

The program drops and recreates the app database on every run, so it's safe to re-run repeatedly.

| Exit code | Meaning |
| --------- | ------- |
| 0 | Every demo behaved as expected |
| 1 | At least one demo failed |
| 2 | Bad or missing `--conn` |

### What each demo shows

| Demo | Shows |
| ---- | ----- |
| 1 | `xmin` as a concurrency token fails with `SQLSTATE 42703` on the first write - loud, not silent |
| 2 | Option A - `INT` version column bumped by a CockroachDB trigger |
| 3 | Option B - `TIMESTAMPTZ ... ON UPDATE now()`, no trigger required |
| 4 | Option C - plain `INT`, incremented in a `SaveChanges` override |
| 5a | An EF `BeginTransactionAsync()` runs at READ COMMITTED, not SERIALIZABLE |
| 5b | That default produces a real lost update |
| 5c | `BeginTransactionAsync(IsolationLevel.Serializable)` raises `40001`; a retry loop preserves both writes |

Demos 2–4 each have two sessions load the same row and both write it. The second write must raise `DbUpdateConcurrencyException`.

### Notes that matter for a migration

`xmin` fails loudly. - There is no silent window where conflicting updates are lost. The first insert or update throws.

`UseXminAsConcurrencyToken()` no longer exists, (it was removed in Npgsql 10; the current PostgreSQL spelling is a shadow property).

```cs
e.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
```

Both forms emit `RETURNING xmin`, so both break on CockroachDB identically.

`crdb_internal_mvcc_timestamp` is not a usable substitute. - It works in `SELECT` and `WHERE`, but not in `RETURNING`, and it's absent from `information_schema.columns` so EF scaffolding never sees it. EF needs `RETURNING` to refresh the tracked entity's token after a write.

Triggers need paren syntax. - CockroachDB rejects `OLD.version` with `42P01`; write `(OLD).version`.

`ON UPDATE version + 1` is not allowed - `variable sub-expressions are not allowed in ON UPDATE` (42601). `ON UPDATE now()` is fine, which is why the integer strategy needs a trigger and the timestamp strategy doesn't.

The isolation-level trap. - The server default is `serializable`, but `BeginTransactionAsync()` with no argument negotiates `read committed`, and CockroachDB v25+ honours that. Demo 5b reproduces a lost update through EF at the default. Pass `IsolationLevel.Serializable` explicitly if you are relying on serializable semantics.

Tokens fire before `40001` does. - On a table that has a concurrency token, a read-modify-write race surfaces as `DbUpdateConcurrencyException`, not `40001`. Demo 5 deliberately uses a token-free table to isolate the retry path. Multi-statement transactions still need a `40001` retry loop.

```csharp
catch (Exception ex) when (Unwrap(ex)?.SqlState == "40001")
```

Note that `PostgresException` arrives wrapped in `DbUpdateException`, so unwrap the inner exception chain rather than catching `PostgresException` directly.

### Generated SQL

| Option | SQL |
| ------ | --- |
| A | UPDATE trigger_product SET price = @p0 WHERE id = @p1 AND version = @p2 RETURNING version; |
| B | UPDATE touch_product SET price = @p0 WHERE id = @p1 AND updated_at = @p2 RETURNING updated_at; |
| C | UPDATE app_product SET price = @p0, version = @p1 WHERE id = @p2 AND version = @p3; |

Options A and B need `RETURNING` because the database generates the new token. Option C doesn't, because the application already knows the value it wrote.

Option C is the most portable - no database objects, identical model against PostgreSQL, SQL Server, and CockroachDB. Option A gives the strictest `rowversion`-like semantics with no application code. Option B has the fewest moving parts but its token is the transaction timestamp, so two updates within one transaction share a value; serializable covers that window.
