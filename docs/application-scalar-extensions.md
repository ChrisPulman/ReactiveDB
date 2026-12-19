# Application scalar extensions

An in-memory `Database` can select immutable application scalar bundles at construction. Typed delegates remain statically rooted through trimming and Native AOT publishing.

```csharp
using ReactiveDB;

var business = new ApplicationScalarExtension("business", "1.0.0", [
    ApplicationScalarFunction.Create<int, int>("app_twice", static value => value * 2),
]);
var database = new Database([business]);
await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
var row = await database.Current.QuerySql(
    "SELECT app_twice(21) AS answer", CancellationToken.None).SingleAsync();
// row["answer"] == 42
```

`INSTALL business` records installation without exposing functions. `LOAD business` activates the selected bundle; repeated loads are idempotent. `information_schema.extensions` includes the application bundle and its installation/loading state. Selecting the same bundle in another database creates an independent activation scope. Registration is fixed at construction and is retained across that database's table snapshots. Each statement captures its visible services when it binds.

Names must start with `app_` followed by ASCII letters, digits or underscores. This namespace is reserved for application functions; built-in names cannot be replaced. Names are case-insensitive. Duplicate function names, including attempted overloads across bundles, and duplicate extension identities fail before activation. Extension identities follow the lowercase static extension identifier rules; versions are semantic versions. The built-in `spatial` identity remains reserved.

This initial API supports unary callbacks with exact `int`, `long`, `double`, `decimal`, `bool` or `string` argument and return types. Use explicit SQL casts when needed. NULL arguments return NULL without calling application code. A reference result may be NULL. Callback failures produce a sanitized `InvalidOperationException`. Callbacks run synchronously once per evaluated non-null call; they should be short and safe for concurrent queries. Captured application state belongs to the caller and may be shared when a descriptor is reused. Query cancellation is checked by the query pipeline; callbacks do not receive a token and cannot be preempted.

Application registration currently targets the in-memory `Database` constructor. It does not persist delegates, load assemblies, discover plugins, grant file access, or alter `DatabaseFile` configuration.

The packaged consumer script `dotnet run --file scripts/TestPackageConsumer.cs -- net10.0` (or `net11.0`) copies `samples/Smoke`, restores the local package, publishes Native AOT and runs `ApplicationExtensionChecks` alongside the existing smoke checks. That consumer exercises actual SQL and verifies INSTALL visibility and isolation from unactivated or unregistered databases.
