# Prepared SQL statements

A database handle owns a set of named SQL templates. Register a template once, then supply typed scalar expressions for each execution. Statement names ignore case. Different handles can use the same name independently.

```csharp
using ReactiveDB;

var db = new Database();
var token = CancellationToken.None;
await db.ExecuteSqlAsync("CREATE TABLE sensor (id INTEGER, reading DOUBLE)", token);
await db.ExecuteSqlAsync("PREPARE log_reading (INTEGER, DOUBLE) AS INSERT INTO sensor VALUES ($1, $2)", token);
await db.ExecuteSqlAsync("EXECUTE log_reading(1, 23.5)", token);
await db.ExecuteSqlAsync("PREPARE lookup AS SELECT reading FROM sensor WHERE id = ?", token);
await foreach (var row in db.Current.QuerySql("EXECUTE lookup(1)", token))
{
    Console.WriteLine(row["reading"]);
}

await db.ExecuteSqlAsync("DEALLOCATE lookup", token);
await db.ExecuteSqlAsync("DEALLOCATE PREPARE log_reading", token);
```

Use `QuerySql` on a snapshot or transaction for reads. Use `ExecuteSqlAsync` for registration, mutations and deallocation. A transaction sees its own staged tables. Template registration and removal take effect immediately on the handle and are independent of transaction rollback. Reopening a file starts a fresh session.

## Parameters

- Each `?` consumes the next positional argument. Numbered parameters such as `$1` can be repeated or reordered. A declaration can include nested type syntax such as `DECIMAL(12,3)`, `INTEGER[]` and `STRUCT(a INTEGER, b VARCHAR)`. The declared list must have one type per positional parameter. Null remains null.
- Use named arguments with the exact spelling of the parameter. For example, `PREPARE sample AS SELECT $reading AS v` accepts `EXECUTE sample(reading := getvariable('latest'))`.
- Use `EXECUTE name` or `EXECUTE name()` when there are no arguments. Mixed parameter styles, incomplete bindings and duplicate argument names are rejected.
- Parameter values remain typed. When values originate outside the application, use `SqlParameters.Prepare` and its `Bind` or `BindNamed` methods from C# so untrusted text never becomes part of a SQL expression.

Registration validates the parameter layout of a single SELECT, VALUES, query with WITH, INSERT, UPDATE or DELETE. Each definition in a parameterized WITH statement must produce a read-only result. The outer statement can query those results or insert them into a table. Table and column binding happens at execution against the selected snapshot. The template reuses parameter parsing. It does not cache a physical plan or query results. A query created before deallocation retains its own binding. Registering the same name twice or executing a missing name raises `InvalidOperationException`.

## Typed sensor readings

The question marks in the common table expression and the outer query consume arguments in statement order. The following example assumes a table named `readings` with `sensor_id` and `reading` columns.

```sql
PREPARE latest_readings (INTEGER, DECIMAL(12,3)) AS
WITH selected AS (SELECT reading FROM readings WHERE sensor_id = ?)
SELECT reading AS "sensor reading" FROM selected WHERE reading >= ?;
EXECUTE latest_readings(2, '19.125');
DEALLOCATE latest_readings;
```

Use `ExecuteSqlAsync` for registration and cleanup, and `QuerySql` to enumerate the result. The declaration applies the same conversions as a table column, including child conversions on lists and structs. A conversion error leaves the registered template available for later calls. The public C# binding methods still require immutable scalar arguments.
