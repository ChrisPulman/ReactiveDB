// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Verifies persistence and recovery behavior in the packaged consumer.</summary>
internal static class SmokeDatabaseChecks
{
    /// <summary>Writes, reopens and validates the durable sample database.</summary>
    /// <param name="database">Populated in-memory database.</param>
    /// <param name="numbers">Table definition for durable rows.</param>
    /// <param name="table">Reactive source table used by final checks.</param>
    /// <returns>Whether every persistence check passed.</returns>
    internal static async Task<bool> VerifyAsync(Database database, TableDefinition<int, int> numbers, Table<int, int> table)
    {
        var current = database.Current.Open(numbers).ReadAsync();
        var lag = await current.Lag(static _ => 0, static x => x).CountAsync().ConfigureAwait(false);
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            await WriteDatabaseAsync(directory.FullName, numbers, current).ConfigureAwait(false);
            await using var recovered = await DatabaseFile.OpenAsync(
                Path.Combine(directory.FullName, "smoke.dbrx"),
                new DatabaseSchema().Register(numbers, SmokeJsonContext.Default.Int32Array),
                CancellationToken.None).ConfigureAwait(false);

            if (!await VerifyRecoveredDatabaseAsync(recovered, lag).ConfigureAwait(false))
            {
                return false;
            }

            const int expectedRows = 2;
            return await PortableChecks.VerifyAsync(directory.FullName).ConfigureAwait(false)
                && await DurableChecks.VerifyWritesAsync(recovered, expectedRows).ConfigureAwait(false)
                && await VerifyFinalCountsAsync(recovered, database, lag, table).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Creates a durable file and persists the sample schema and mutations.</summary>
    /// <param name="directory">Temporary output directory.</param>
    /// <param name="numbers">Table definition.</param>
    /// <param name="current">Initial rows to persist.</param>
    /// <returns>Completes after both database writes finish.</returns>
    private static async Task WriteDatabaseAsync(
        string directory,
        TableDefinition<int, int> numbers,
        IAsyncEnumerable<int> current)
    {
        var schema = new DatabaseSchema().Register(numbers, SmokeJsonContext.Default.Int32Array);
        await using var file = await DatabaseFile.OpenAsync(Path.Combine(directory, "smoke.dbrx"), schema, CancellationToken.None).ConfigureAwait(false);
        _ = await file.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(numbers).InsertFromAsync(current, token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE readings (samples INTEGER[][])", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO readings VALUES ([[1,2],[]])", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE copied AS SELECT id FROM numbers", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE SEQUENCE ids", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE events (id BIGINT PRIMARY KEY DEFAULT nextval('ids'))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO events DEFAULT VALUES", token).ConfigureAwait(false);
                const string create = "CREATE TABLE amounts (id INTEGER PRIMARY KEY, code INTEGER UNIQUE, amount DECIMAL(8,2) DEFAULT 1 CHECK (amount > 0))";
                _ = await transaction.ExecuteSqlAsync(create, token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO amounts (id, code) SELECT id, id AS code FROM copied", token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
        _ = await file.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(numbers).InsertAsync([int.MaxValue], token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE details (code INT REFERENCES amounts(code))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE places (location STRUCT(city VARCHAR, point INT[2]))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO places VALUES (struct_pack(city := 'York', point := [1,2]))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE INDEX detail_code ON details(code)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE UNIQUE INDEX copied_id ON copied(id)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO details SELECT code FROM amounts", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("ALTER TABLE details ADD COLUMN units INT DEFAULT 1", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("ALTER TABLE details RENAME COLUMN units TO quantity", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE VIEW units (code) AS SELECT code FROM details WHERE quantity = 1", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("UPDATE amounts SET amount = amount + 1", token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Checks catalog metadata and mutations after reopening.</summary>
    /// <param name="recovered">Reopened database.</param>
    /// <param name="lag">Expected row count.</param>
    /// <returns>Whether the recovered state matched expectations.</returns>
    private static async Task<bool> VerifyRecoveredDatabaseAsync(DatabaseFile recovered, long lag)
    {
        const string metadata = "SELECT data_type FROM information_schema.columns WHERE table_name = 'details' AND column_name = 'quantity'";
        var field = await recovered.Current.QuerySql(metadata, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (field["data_type"] is not "INTEGER")
        {
            return false;
        }

        _ = await recovered.ExecuteSqlAsync("INSERT INTO details (code) VALUES (1)", CancellationToken.None).ConfigureAwait(false);
        _ = await recovered.ExecuteSqlAsync("UPDATE details SET quantity = DEFAULT WHERE code = 1", CancellationToken.None).ConfigureAwait(false);
        var matches = await recovered.Current.QuerySql("SELECT code FROM units WHERE code = 1", CancellationToken.None).CountAsync().ConfigureAwait(false);
        _ = await recovered.ExecuteSqlAsync("DROP INDEX copied_id", CancellationToken.None).ConfigureAwait(false);
        var restoredCount = await recovered.Current.QuerySql("SELECT id FROM numbers", CancellationToken.None).CountAsync().ConfigureAwait(false);
        await recovered.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
        var imported = await recovered.Current.QuerySql("SELECT id FROM amounts WHERE amount = 2", CancellationToken.None).CountAsync().ConfigureAwait(false);
        var ignored = await recovered.ExecuteSqlAsync("INSERT INTO amounts (id, code) VALUES (5, 1) ON CONFLICT(code) DO NOTHING", CancellationToken.None).ConfigureAwait(false);
        const int expectedDetails = 2;
        return matches == expectedDetails
            && restoredCount == lag + 1
            && imported == lag
            && ignored == 0;
    }

    /// <summary>Checks in-memory and recovered row counts.</summary>
    /// <param name="recovered">Reopened database.</param>
    /// <param name="database">Populated in-memory database.</param>
    /// <param name="lag">Expected row count.</param>
    /// <param name="table">Reactive source table.</param>
    /// <returns>Whether all row counts matched.</returns>
    private static async Task<bool> VerifyFinalCountsAsync(DatabaseFile recovered, Database database, long lag, Table<int, int> table)
    {
        var catalog = await database.Current.QuerySql("SELECT COUNT(DISTINCT id) AS n FROM numbers WHERE id IS NOT NULL", CancellationToken.None)
            .SingleAsync().ConfigureAwait(false);
        const string combined = "WITH t AS (SELECT id FROM numbers) SELECT id FROM t SEMI JOIN numbers USING (id) UNION BY NAME SELECT id FROM (SELECT id FROM t) AS nested";
        var matchCount = await database.Current.QuerySql(combined, CancellationToken.None).CountAsync().ConfigureAwait(false);
        var restoredCount = await recovered.Current.QuerySql("SELECT id FROM numbers", CancellationToken.None).CountAsync().ConfigureAwait(false);
        return catalog["n"] is long count
            && count == lag
            && matchCount == lag
            && restoredCount == table.Current.Rows.Count + 1;
    }
}
