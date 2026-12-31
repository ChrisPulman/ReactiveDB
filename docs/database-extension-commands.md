# Database extension commands

`Database.ExecuteSqlAsync` and `DatabaseFile.ExecuteSqlAsync` accept `INSTALL spatial`, `LOAD spatial`, and `INSTALL AND LOAD spatial`. Each command returns zero affected rows. Installation records availability; loading activates the statically compiled spatial service for that database. No downloads or dynamic assemblies are involved.

```csharp
using ReactiveDB;

var cancellationToken = CancellationToken.None;
var database = new Database();
await database.ExecuteSqlAsync("INSTALL AND LOAD spatial", cancellationToken);
var rows = database.Current.QuerySql("SELECT ST_X(ST_Point(1, 2)) AS x", cancellationToken);
```

Spatial functions require explicit loading. Each database has an independent scope. Committed table versions retain their database's scope; each statement captures the currently activated service when it binds. Already bound queries retain that service during deferred enumeration.

An application adds its own extensions with a [manifest](application-extensions.md).

Extension commands do not create transactions, advance catalog versions, wake watchers, create checkpoint files, or append journal segments. Cancellation before activation leaves services unpublished. Unknown identifiers and malformed commands fail without catalog changes.

A file database releases its extension dispatcher during asynchronous disposal. Reopening the file creates a fresh activation scope; load spatial again before using its functions. Persisted table rows retain their normal recovery behavior.
