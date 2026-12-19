// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises portable persistence and columnar public APIs.</summary>
internal static class PortableChecks
{
    /// <summary>Portable text column.</summary>
    private const string Label = "label";

    /// <summary>Checks Unicode text scalar results.</summary>
    /// <param name="snapshot">Catalog used for scalar evaluation.</param>
    /// <returns>Whether all text operations matched.</returns>
    internal static async Task<bool> VerifyTextAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = "SELECT reverse('a😀') AS r, substring_grapheme('AéB', 2, 1) AS g, contains('abc','b') AS found";
        var sliced = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return sliced["r"] is "😀a" && sliced["g"] is "é" && sliced["found"] is true;
    }

    /// <summary>Verifies bindings, batches, stream backups and dictionary Parquet.</summary>
    /// <param name="directory">Existing temporary output directory.</param>
    /// <returns>Whether every materialized result matched.</returns>
    internal static async Task<bool> VerifyAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var database = new Database();
        const string script = "BEGIN; CREATE TABLE portable (id INTEGER PRIMARY KEY, label VARCHAR); INSERT INTO portable VALUES (1, NULL); COMMIT;";
        if (await database.ExecuteBatchAsync(script, CancellationToken.None).ConfigureAwait(false) != 1)
        {
            return false;
        }

        const string unicode = "東京😀 O'Brien";
        const int secondId = 2;
        var insert = SqlParameters.Prepare("INSERT INTO portable VALUES (?, ?)").Bind(secondId, unicode);
        if (await insert.ExecuteAsync(database, CancellationToken.None).ConfigureAwait(false) != 1)
        {
            return false;
        }

        var select = SqlParameters.Prepare("SELECT label FROM portable WHERE id = $id");
        var selected = await select.BindNamed(new Dictionary<string, object?> { ["id"] = secondId })
            .Query(database.Current, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (selected[Label] is not unicode)
        {
            return false;
        }

        return await CheckCatalogAsync(database.Current).ConfigureAwait(false)
            && await CheckBackupAsync(directory, database).ConfigureAwait(false);
    }

    /// <summary>Checks table and schema discovery in the packaged consumer.</summary>
    /// <param name="snapshot">Populated catalog.</param>
    /// <returns>Whether both discovery statements returned the expected rows.</returns>
    private static async Task<bool> CheckCatalogAsync(DatabaseSnapshot snapshot)
    {
        var table = await snapshot.QuerySql("SHOW", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var schemas = await snapshot.QuerySql("SHOW SCHEMAS FROM \"ReactiveDB\"", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return table["name"] is "portable" && schemas is [var systemSchema, var mainSchema]
            && systemSchema["schema_name"] is "information_schema" && mainSchema["schema_name"] is "main";
    }

    /// <summary>Checks stream backup, integrity and reopen.</summary>
    /// <param name="directory">Temporary output directory.</param>
    /// <param name="database">Populated database.</param>
    /// <returns>Whether persistence and columnar checks matched.</returns>
    private static async Task<bool> CheckBackupAsync(string directory, Database database)
    {
        const int secondId = 2;
        const string unicode = "東京😀 O'Brien";
        var schema = new DatabaseSchema();
        var path = Path.Combine(directory, "portable-backup.dbrx");
        await using (var backup = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await DatabaseBackup.WriteToStreamAsync(database.Current, backup, schema, CancellationToken.None).ConfigureAwait(false);
        }

        var verified = await DatabaseIntegrity.CheckAsync(path, schema, CancellationToken.None).ConfigureAwait(false);
        var checkedRows = await verified.QuerySql("SELECT label FROM portable ORDER BY id", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None).ConfigureAwait(false);
        var restored = await reopened.Current.QuerySql("SELECT label FROM portable ORDER BY id", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (checkedRows.Length != secondId || restored.Length != secondId || checkedRows[0][Label] is not null
            || restored[0][Label] is not null || checkedRows[1][Label] is not unicode || restored[1][Label] is not unicode)
        {
            return false;
        }

        return await CheckParquetAsync(reopened.Current).ConfigureAwait(false) && await CheckArrowAsync().ConfigureAwait(false) && await WriterChecks.VerifyAsync().ConfigureAwait(false);
    }

    /// <summary>Checks dictionary output, materialized input and schema path projection.</summary>
    /// <param name="snapshot">Reopened catalog.</param>
    /// <returns>Whether metadata and all rows matched.</returns>
    private static async Task<bool> CheckParquetAsync(DatabaseSnapshot snapshot)
    {
        await using var parquet = new MemoryStream();
        var columns = new Dictionary<string, Type> { [Label] = typeof(string) };
        const string repeated = "SELECT label FROM portable UNION ALL SELECT label FROM portable";
        var source = snapshot.QuerySql(repeated, CancellationToken.None);
        var written = await Parquet.WriteAsync(source, columns, parquet, ParquetCompression.Uncompressed, true, true, CancellationToken.None).ConfigureAwait(false);
        parquet.Position = 0;
        var metadata = await Parquet.ReadFileMetadataAsync(parquet, CancellationToken.None).ConfigureAwait(false);
        parquet.Position = 0;
        var actual = await Parquet.ReadAsync(parquet, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        const string schemaSql = "SELECT LIST_EXTRACT(field_path, 1) AS segment FROM parquet_schema('input') WHERE name = 'label'";
        var schema = await parquet.QuerySchemaAsync(schemaSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int expectedRows = 4;
        var nulls = 0;
        var texts = 0;
        foreach (var row in actual)
        {
            if (row[Label] is null)
            {
                nulls++;
            }

            if (row[Label] is "東京😀 O'Brien")
            {
                texts++;
            }
        }

        const int expectedCopies = 2;
        return written == expectedRows && metadata.RowCount == expectedRows && metadata.ColumnCount == 1
            && metadata.RowGroupCount == 1 && actual.Length == expectedRows
            && schema["segment"] is Label
            && (nulls, texts) == (expectedCopies, expectedCopies);
    }

    /// <summary>Checks an Arrow IPC stream written by the independent Apache Arrow C# implementation.</summary>
    /// <returns>Whether every value, null, Boolean, signed zero, NaN and infinity matched.</returns>
    /// <remarks>The bytes are smoke.arrows from docs/arrow-ipc/Generate.cs.</remarks>
    private static async Task<bool> CheckArrowAsync()
    {
        const string stream =
            "/////ygBAAAQAAAAAAAKAAwABgAFAAgACgAAAAABBAAMAAAACAAIAAAABAAIAAAABAAAAAUAAADMAAAAmAAAAGgAAAA4AAAABAAA"
            + "AIT///8AAAEDEAAAAAQAAADO////AAABAAUAAABzY2FsZQAAAAwAEgAIAAYABwAMAAwAAAAAAAEDGAAAAAwAAAAAAAYACAAGAAYA"
            + "AAAAAAIABQAAAHJhdGlvAAAA4P///wAAAQYMAAAABAAAANT///8EAAAAZmxhZwAAAAAMABAACAAGAAcADAAMAAAAAAABBRAAAAAI"
            + "AAAABAAEAAQAAAAFAAAAbGFiZWwAAAAMABAACAAAAAcADAAMAAAAAAAAAhwAAAAMAAAACAAMAAgABwAIAAAAAAAAASAAAAACAAAA"
            + "aWQAAP////9YAQAAFAAAAAAAAAAMABYABgAFAAgADAAMAAAAAAMEABgAAAAAAgAAAAAAAAAACgAYAAwABAAIAAoAAADMAAAAEAAA"
            + "AAIAAAAAAAAAAAAAAAsAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAEAAAAAAAAAAQAAAAAAAAACAAAAAAAAAAEAA"
            + "AAAAAAAAwAAAAAAAAABAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAQAAAAAAAEAAAAAAAAAAQAEAAAAAAAAAAAAAAAAAAEABAAAA"
            + "AAAAQAAAAAAAAACAAQAAAAAAAEAAAAAAAAAAwAEAAAAAAABAAAAAAAAAAAAAAAAFAAAAAgAAAAAAAAAAAAAAAAAAAAIAAAAAAAAA"
            + "AQAAAAAAAAACAAAAAAAAAAAAAAAAAAAAAgAAAAAAAAAAAAAAAAAAAAIAAAAAAAAAAQAAAAAAAAABAAAAAgAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAGAAAABgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAADmnbHkuqwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAACAAAAAAAAA8H8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAA"
            + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADA/wAAAAAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP////8AAAAA";
        await using var input = new MemoryStream(Convert.FromBase64String(stream), false);
        var rows = await ArrowIpc.ReadStreamAsync(input, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        const int secondId = 2;
        return rows.Length == secondId && CheckFirstArrowRow(rows[0])
            && rows[1]["id"] is secondId && rows[1][Label] is null && rows[1]["flag"] is false
            && rows[1]["ratio"] is double.PositiveInfinity && rows[1]["scale"] is null;
    }

    /// <summary>Checks text, Boolean, negative zero and NaN in the first Arrow row.</summary>
    /// <param name="row">The first decoded row.</param>
    /// <returns>Whether every value matched.</returns>
    private static bool CheckFirstArrowRow(IReadOnlyDictionary<string, object?> row) =>
        row["id"] is 1 && row[Label] is "東京" && row["flag"] is true
        && row["ratio"] is double ratio && ratio == 0 && double.IsNegative(ratio)
        && row["scale"] is float scale && float.IsNaN(scale);
}
