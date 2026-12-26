# Application scalar extensions

An in-memory `Database` can select immutable application scalar bundles at construction. Typed delegates remain statically rooted through trimming and Native AOT publishing.

```csharp
using System;
using System.Threading;
using ReactiveDB;

var business = new ApplicationScalarExtension("business", "1.0.0", [
    ApplicationScalarFunction.Create<int>("app_one", static () => 1),
    ApplicationScalarFunction.Create<int, int>("app_twice", static value => value * 2,
        ScalarVolatility.Immutable),
    ApplicationScalarFunction.Create<int, int, int>("app_add", static (a, b) => a + b),
    ApplicationScalarFunction.Create<int, int, int, int>("app_add3", static (a, b, c) => a + b + c),
    ApplicationScalarFunction.Create("app_sum4",
        [typeof(int), typeof(int), typeof(int), typeof(int)], typeof(int),
        static (values, token) =>
        {
            token.ThrowIfCancellationRequested();
            var sum = 0;
            foreach (var value in values)
                sum += value is int number ? number : 0;
            return sum;
        }, ScalarNullHandling.CalledOnNull, ScalarVolatility.Immutable),
]);
var database = new Database([business]);
await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
await foreach (var row in database.Current.QuerySql(
    "SELECT app_one() AS one, app_twice(21) AS twice, app_add(2, 3) AS pair, " +
    "app_add3(1, 2, 3) AS triple, app_sum4(1, 2, 3, CAST(NULL AS INTEGER)) AS total",
    CancellationToken.None))
{
    Console.WriteLine($"{row["one"]}, {row["twice"]}, {row["pair"]}, {row["triple"]}, {row["total"]}");
}
// Prints: 1, 42, 5, 6, 6
```

`INSTALL business` records installation without exposing functions. `LOAD business` activates the selected bundle; repeated loads are idempotent. `information_schema.extensions` includes the application bundle and its installation/loading state. Selecting the same bundle in another database creates an independent activation scope. Registration is fixed at construction and is retained across that database's table snapshots. Each statement captures its visible services when it binds. A call to an `app_` function that no active extension provides fails with a `FormatException` that starts with `ExtensionNotBundled`.

Names must start with `app_` followed by ASCII letters, digits or underscores. This namespace is reserved for application functions; built-in names cannot be replaced. Names are case-insensitive. Duplicate function names, including attempted overloads across bundles, and duplicate extension identities fail before activation. Extension identities follow the lowercase static extension identifier rules; versions are semantic versions. The built-in `spatial` identity remains reserved.

Typed factories accept zero through three arguments. The span factory accepts an explicit array of argument types, a return type and an `ApplicationScalarCallback`, so it can declare other arities. All declared argument and result types must be exact `int`, `long`, `double`, `decimal`, `bool` or `string` values. Use explicit SQL casts when needed. The callback must return the declared CLR type or null. The span is available only during the synchronous callback and must not be retained.

Typed factories use `ScalarNullHandling.Strict`. Any NULL argument skips the callback and produces NULL after argument type validation. The span factory defaults to `Strict` and can select `ScalarNullHandling.CalledOnNull` to receive null values, as in the example. `ScalarVolatility.Immutable` declares equal inputs produce equal results, `Stable` declares results stable within a statement, and `Volatile` permits a different result on every call. The default is `Volatile`. Constant-only expressions require immutable functions. `TRY` rejects volatile callbacks. When an `ORDER BY` alias refers to a volatile projection, sorting retains the generated value for output. These policies do not memoize results across rows.

Callbacks run synchronously once per evaluated call that is not skipped by the null policy. They should be short and safe for concurrent queries. Captured state belongs to the caller and may be shared when a descriptor is reused. The span callback receives the statement cancellation token. Direct SQL queries also observe independent cancellation supplied during enumeration. Typed callbacks do not receive a token. The query pipeline checks cancellation, but cannot preempt a callback. Callback failures produce a sanitized `InvalidOperationException`, while cancellation is propagated.

Application registration currently targets the in-memory `Database` constructor. It does not persist delegates, load assemblies, discover plugins, grant file access, or alter `DatabaseFile` configuration. To store application types in a database file, use [extension codecs](ExtensionCodecs.md).

The packaged consumer script `dotnet run --file scripts/TestPackageConsumer.cs -- net10.0` (or `net11.0`) copies `samples/Smoke`, restores the local package, publishes Native AOT and runs `ApplicationExtensionChecks` alongside the existing smoke checks. That consumer exercises actual SQL and verifies INSTALL visibility and isolation from unactivated or unregistered databases.
