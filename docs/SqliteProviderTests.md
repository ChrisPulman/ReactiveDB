# SQLite provider integration tests

The `tests/ReactiveDB.Sqlite.IntegrationTests` suite exercises ReactiveDB's relational APIs and SQLite live adapter against the real Microsoft.Data.Sqlite provider. Microsoft.Data.Sqlite is a test-only dependency managed in `Directory.Packages.props`. Applications supply their own relational provider.

Run the TUnit executable from the repository root with `dotnet run --project tests/ReactiveDB.Sqlite.IntegrationTests/ReactiveDB.Sqlite.IntegrationTests.csproj --framework net10.0 --configuration Release`. Use `--framework net11.0` to exercise the other target when its SDK is installed. The command builds and runs the suite. Package restore requires the configured package sources on the first run.

Each fixture opens a uniquely named shared in-memory SQLite database. An anchor connection keeps that database alive while the adapter opens fresh owned connections. Connection pooling is disabled and foreign-key enforcement is enabled. Disposing the fixture releases the database. Tests require no database server, credentials, user database files, or network database connection.

The suite covers streamed query results and typed projection, deferred execution and cancellation, transaction and savepoint behavior, prepared and atomic batches, parameterized binary and temporal values, quoted identifiers, generated columns, expression indexes, and UPSERT RETURNING. Assertions check returned values and the state visible to new connections after commit or rollback. Recording-provider tests remain useful for deterministic command configuration and lifecycle checks.

These tests establish behavior with Microsoft.Data.Sqlite and its bundled SQLite engine. They do not establish PostgreSQL, MySQL, or SQL Server compatibility, measure performance, or cover disk durability, WAL recovery, multi-process contention, deployment packaging, or native AOT publishing. Shared-memory connections also do not reproduce every locking or storage characteristic of a file-backed database. Provider-specific asynchronous and cancellation behavior remains subject to the SQLite provider's implementation.
