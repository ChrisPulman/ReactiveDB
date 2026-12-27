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

    /// <summary>Typed Boolean column.</summary>
    private const string Flag = "flag";

    /// <summary>Typed signed 64-bit column.</summary>
    private const string Count = "count";

    /// <summary>Typed unsigned 64-bit column.</summary>
    private const string Size = "size";

    /// <summary>Typed floating-point column.</summary>
    private const string Ratio = "ratio";

    /// <summary>Typed binary column.</summary>
    private const string Payload = "payload";

    /// <summary>Typed UUID column.</summary>
    private const string Key = "key";

    /// <summary>Typed column count.</summary>
    private const int ColumnCount = 6;

    /// <summary>Binary payload length.</summary>
    private const int PayloadLength = 2;

    /// <summary>Parquet magic length.</summary>
    private const int MagicLength = 4;

    /// <summary>Gets the UUID written in network byte order.</summary>
    private static Guid TypedKey { get; } = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");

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
            && await CheckMacroAndSearchPathAsync().ConfigureAwait(false)
            && await CheckBackupAsync(directory, database).ConfigureAwait(false)
            && await TransferChecks.VerifyAsync(directory).ConfigureAwait(false);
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

    /// <summary>Checks macro binding and changed search path in the packaged consumer.</summary>
    /// <returns>Whether macro results and search path membership matched.</returns>
    private static async Task<bool> CheckMacroAndSearchPathAsync()
    {
        var database = new Database();
        const string script = "CREATE MACRO combine(a, b := 2) AS a + b, (a, b, c) AS a * b * c; "
            + "CREATE SCHEMA reporting; SET search_path = 'reporting,main'";
        _ = await database.ExecuteBatchAsync(script, CancellationToken.None).ConfigureAwait(false);
        const string sql = "SELECT CAST(combine(3) AS BIGINT) AS default_value, CAST(combine(b := 4, a := 3) AS BIGINT) AS named_value, "
            + "CAST(combine(2, c => 4, b => 3) AS BIGINT) AS overload_value, current_schemas(false) AS schemas, "
            + "in_search_path('reactivedb', 'reporting') AS included, in_search_path('reactivedb', 'hidden') AS excluded";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const long defaultValue = 5;
        const long namedValue = 7;
        const long overloadValue = 24;
        return row["default_value"] is defaultValue && row["named_value"] is namedValue
            && row["overload_value"] is overloadValue
            && row["schemas"] is IReadOnlyList<object?> schemas && schemas is ["reporting", "main"]
            && row["included"] is true && row["excluded"] is false;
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

        return await CheckParquetAsync(reopened.Current).ConfigureAwait(false) && await CheckParquetTypesAsync().ConfigureAwait(false)
            && await CheckArrowAsync().ConfigureAwait(false)
            && await WriterChecks.VerifyAsync().ConfigureAwait(false);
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

    /// <summary>Round-trips typed columns through Zstandard pages and rejects truncated and encrypted input.</summary>
    /// <returns>Whether values, nulls and both rejections matched.</returns>
    private static async Task<bool> CheckParquetTypesAsync()
    {
        var schema = new Dictionary<string, Type> { [Flag] = typeof(bool), [Count] = typeof(long), [Size] = typeof(ulong), [Ratio] = typeof(double), [Payload] = typeof(byte[]), [Key] = typeof(Guid) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Flag] = true, [Count] = long.MinValue, [Size] = ulong.MaxValue, [Ratio] = -0D, [Payload] = new byte[] { 0, byte.MaxValue }, [Key] = TypedKey },
            new Dictionary<string, object?>(),
        ];
        await using var parquet = new MemoryStream();
        var written = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, parquet, ParquetCompression.Zstandard, CancellationToken.None).ConfigureAwait(false);
        parquet.Position = 0;
        var actual = await Parquet.ReadAsync(parquet, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        var whole = parquet.ToArray();
        return written == rows.Length && actual.Length == rows.Length && CheckTypedRow(actual[0]) && CheckNullRow(actual[1])
            && await RejectsAsync<FormatException>(whole[..^1]).ConfigureAwait(false)
            && await RejectsAsync<System.Security.Cryptography.CryptographicException>([.. "PARE"u8, .. whole[MagicLength..^MagicLength], .. "PARE"u8]).ConfigureAwait(false);
    }

    /// <summary>Checks exact typed values in the first round-tripped row.</summary>
    /// <param name="row">The decoded row.</param>
    /// <returns>Whether every value matched.</returns>
    private static bool CheckTypedRow(IReadOnlyDictionary<string, object?> row) =>
        row[Flag] is true && row[Count] is long.MinValue && row[Size] is ulong.MaxValue
        && row[Ratio] is double ratio && double.IsNegative(ratio)
        && row[Payload] is byte[] { Length: PayloadLength } payload && payload[1] == byte.MaxValue && row[Key] is Guid key && key == TypedKey;

    /// <summary>Checks that every column of an absent-value row decoded as null.</summary>
    /// <param name="row">The decoded row.</param>
    /// <returns>Whether every value was null.</returns>
    private static bool CheckNullRow(IReadOnlyDictionary<string, object?> row)
    {
        foreach (var value in row.Values)
        {
            if (value is not null)
            {
                return false;
            }
        }

        return row.Count == ColumnCount;
    }

    /// <summary>Checks that malformed Parquet bytes fail with the expected exception type.</summary>
    /// <typeparam name="TException">The expected exception.</typeparam>
    /// <param name="bytes">The malformed file.</param>
    /// <returns>Whether reading failed as expected.</returns>
    private static async Task<bool> RejectsAsync<TException>(byte[] bytes)
        where TException : Exception
    {
        await using var input = new MemoryStream(bytes, false);
        try
        {
            _ = await Parquet.ReadAsync(input, CancellationToken.None).CountAsync().ConfigureAwait(false);
            return false;
        }
        catch (TException)
        {
            return true;
        }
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
            && rows[1]["id"] is secondId && rows[1][Label] is null && rows[1][Flag] is false
            && rows[1][Ratio] is double.PositiveInfinity && rows[1]["scale"] is null
            && await CheckArrowWindowAsync().ConfigureAwait(false)
            && await ArrowWideChecks.VerifyAsync().ConfigureAwait(false);
    }

    /// <summary>Exports a nonzero dictionary slice through both IPC formats.</summary>
    /// <returns>Whether the decoded values survived the round trip.</returns>
    /// <remarks>Input is the independent dictionary.arrows fixture from docs/arrow-ipc/Generate.cs.</remarks>
    private static async Task<bool> CheckArrowWindowAsync()
    {
        const int length = 2;
        const string encoded =
            "/////4gAAAAQAAAAAAAKAAwABgAFAAgACgAAAAABBAAEAAAAzP///wQAAAABAAAAFAAAAAAADgAUAAgABgAHAAwAEAAOAAAAAAAB"
            + "BTgAAAAwAAAADAAAAAgACAAAAAQACAAAAAwAAAAIAAwACAAHAAgAAAAAAAABIAAAAAQABAAEAAAAAwAAAHRhZwAAAAAA/////6gA"
            + "AAAUAAAAAAAAAAwAFAAGAAUACAAMAAwAAAAAAgQAFAAAAIAAAAAAAAAACAAKAAAABAAIAAAAEAAAAAAACgAYAAwABAAIAAoAAABM"
            + "AAAAEAAAAAIAAAAAAAAAAAAAAAMAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAEAAAAAAAAAAQAAAAAAAAAAAAAAA"
            + "AQAAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
            + "AAAAAAAAAAAAeHkAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP//"
            + "//+IAAAAFAAAAAAAAAAMABYABgAFAAgADAAMAAAAAAMEABgAAABAAAAAAAAAAAAACgAYAAwABAAIAAoAAAA8AAAAEAAAAAMAAAAA"
            + "AAAAAAAAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAABAAAAAwAAAAAAAAAAAAAAAAAAAAAAAAABAAAA"
            + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD/////AAAAAA==";
        var token = CancellationToken.None;
        await using var input = new MemoryStream(Convert.FromBase64String(encoded), false);
        var batch = await ArrowIpc.ReadBatchesAsync(input, token).SingleAsync(token).ConfigureAwait(false);
        await using var file = new MemoryStream();
        _ = await ArrowIpc.WriteFileAsync(batch.Slice(1, length), file, token).ConfigureAwait(false);
        file.Position = 0;
        var window = await ArrowIpc.ReadFileBatchesAsync(file, token).SingleAsync(token).ConfigureAwait(false);
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(window, output, token).ConfigureAwait(false);
        output.Position = 0;
        var result = await ArrowIpc.ReadBatchesAsync(output, token).SingleAsync(token).ConfigureAwait(false);
        return result.Length == length && result.GetValue(0, 0) is "y" && result.GetValue(1, 0) is "x";
    }

    /// <summary>Checks text, Boolean, negative zero and NaN in the first Arrow row.</summary>
    /// <param name="row">The first decoded row.</param>
    /// <returns>Whether every value matched.</returns>
    private static bool CheckFirstArrowRow(IReadOnlyDictionary<string, object?> row) =>
        row["id"] is 1 && row[Label] is "東京" && row[Flag] is true
        && row[Ratio] is double ratio && ratio == 0 && double.IsNegative(ratio)
        && row["scale"] is float scale && float.IsNaN(scale);
}
