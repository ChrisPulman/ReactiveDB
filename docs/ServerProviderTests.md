# Live server verification

Run the same TUnit suite against each [live database adapter](LiveDatabases.md). Install the .NET 10 and 11 SDKs and build once from the repository root.

```sh
dotnet build tests/ReactiveDB.Server.IntegrationTests -c Release -warnaserror
```

On Windows with SQL Server LocalDB installed, run the following command.

```sh
dotnet run --file scripts/TestLiveServers.cs -- sqlserver
```

For PostgreSQL 17 and MySQL 8.4, run these commands with Docker configured for local Linux containers. On Windows, append `--wsl-podman` to use rootless Podman in the default WSL distribution.

```sh
dotnet run --file scripts/TestLiveServers.cs -- postgresql
dotnet run --file scripts/TestLiveServers.cs -- mysql
```

The launcher runs .NET 10 and .NET 11 separately. Each process gets a fresh LocalDB instance using integrated authentication or a container from a pinned image with a random password and a loopback port. The launcher removes the instance or container on exit. Missing prerequisites fail the run. Provider packages are test dependencies only.

The fixture seeds five events with repeated device names, a null reading and a string containing SQL syntax. Tests check catalog metadata, projections, filters, paging, parameter binding, reader disposal, multiple results, cancellation, prepared batches and rollback. The concurrency test holds two transactions open until both have written different keys. Savepoint tests verify that a failed child write disappears while both surrounding writes commit.

These runs exercise local provider behavior. They do not establish remote TLS interoperability, failover behavior, Native AOT support for third-party drivers or performance under sustained load.
