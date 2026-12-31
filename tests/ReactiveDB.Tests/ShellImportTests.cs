// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>OPS-09: verifies shell import framing, constraints, options and atomicity.</summary>
public sealed class ShellImportTests
{
    /// <summary>SQL shell RejectOption value.</summary>
    private const string RejectOption = "--reject-limit";

    /// <summary>SQL shell IdSchema value.</summary>
    private const string IdSchema = "id INTEGER";

    /// <summary>SQL shell SkipOption value.</summary>
    private const string SkipOption = "--skip";

    /// <summary>CSV import format switch.</summary>
    private const string CsvFormat = "--csv";

    /// <summary>Explicit creation switch.</summary>
    private const string CreateTarget = "--create";

    /// <summary>Explicit schema option.</summary>
    private const string SchemaOption = "--schema";

    /// <summary>Ordered imported rows.</summary>
    private const string OrderedRows = "SELECT * FROM t ORDER BY id";

    /// <summary>All imported rows.</summary>
    private const string AllRows = "SELECT * FROM t";

    /// <summary>Label column name.</summary>
    private const string LabelColumn = "label";

    /// <summary>Integer larger than the exact double mantissa range.</summary>
    private const long LargeInteger = 9_007_199_254_740_993L;

    /// <summary>Expected number of imported rows.</summary>
    private const int TwoRows = 2;

    /// <summary>Default column value.</summary>
    private const int DefaultQuantity = 5;

    /// <summary>Generated column value.</summary>
    private const int GeneratedQuantity = 6;

    /// <summary>Preserves quoted records and SQL-looking data without interpreting field values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesQuotedRecords()
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync("\uFEFFid,text\r\n1,\"first\r\nsecond \"\"quoted\"\"\"\r\n2,\"x'); DROP TABLE t; --\"", CsvFormat, CreateTarget, SchemaOption, "id INTEGER PRIMARY KEY, text VARCHAR");
        var rows = await fixture.Connection.QuerySql(OrderedRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        await Assert.That(rows[0]["text"]).IsEqualTo("first\r\nsecond \"quoted\"");
        await Assert.That(rows[1]["text"]).IsEqualTo("x'); DROP TABLE t; --");
        await Assert.That(fixture.Diagnostics.ToString()).IsEqualTo($"Imported 2 rows; rejected 0 rows.{Environment.NewLine}");
    }

    /// <summary>Default imports roll back every earlier row on constraint or framing failure.</summary>
    /// <param name="data">Invalid input after one valid record.</param>
    /// <param name="records">Complete records read up to the failure, including the header.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id,text\n1,good\n1,duplicate", 3)]
    [Arguments("id,text\n1,good\n2,\"unfinished\n3,apparently-valid", 2)]
    [Arguments("id,text\n1,good\n2,extra,column", 3)]
    [Arguments("id,text\n1,good\nbad,invalid", 3)]
    [Arguments("id,\n1,good", 1)]
    public async Task RollsBackDefaultImport(string data, int records)
    {
        await using var fixture = new ImportFixture();
        _ = await fixture.Connection.ExecuteSqlAsync("CREATE TABLE t(id INTEGER PRIMARY KEY, text VARCHAR)", CancellationToken.None);
        await Assert.That(async () => await fixture.LoadAsync(data, CsvFormat, "--append")).Throws<Exception>();
        var rows = await fixture.Connection.QuerySql(AllRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(fixture.Diagnostics.ToString()).IsEqualTo($"Imported 0 rows; import rolled back after reading {records} records.{Environment.NewLine}");
        await Assert.That(fixture.Connection.InTransaction).IsFalse();
    }

    /// <summary>Explicit reject mode bounds diagnostics and preserves valid rows with row-level savepoints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsRowsExplicitly()
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync("id\n1\n1\n2", CsvFormat, RejectOption, "1", CreateTarget, SchemaOption, "id INTEGER PRIMARY KEY");
        var rows = await fixture.Connection.QuerySql(OrderedRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        await Assert.That(fixture.Diagnostics.ToString().Contains("Import record 3", StringComparison.Ordinal)).IsTrue();
        await Assert.That(fixture.Diagnostics.ToString().Contains("Imported 2 rows; rejected 1 rows.", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Exceeding the explicit rejection bound restores the original catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectLimitRollsBackCreation()
    {
        await using var fixture = new ImportFixture();
        await Assert.That(async () => await fixture.LoadAsync("id\n1\n1\n1", CsvFormat, RejectOption, "1", CreateTarget, SchemaOption, "id INTEGER PRIMARY KEY")).Throws<FormatException>();
        await Assert.That(fixture.Connection.InTransaction).IsFalse();
        await Assert.That(async () => await fixture.Connection.QuerySql(AllRows, CancellationToken.None).ToArrayAsync()).Throws<Exception>();
    }

    /// <summary>Skip counts complete records, delimiters and null markers retain their exact semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsesCsvOptions()
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync(
            "\"skip\nrecord\"\nid;label\n1;NULL\n2;\"NULL\"",
            CsvFormat,
            "--header",
            SkipOption,
            "1",
            "--delimiter",
            ";",
            "--nullvalue",
            "NULL",
            CreateTarget,
            SchemaOption,
            "id INTEGER, label VARCHAR");
        var rows = await fixture.Connection.QuerySql(OrderedRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][LabelColumn]).IsNull();
        await Assert.That(rows[1][LabelColumn]).IsEqualTo("NULL");
    }

    /// <summary>No-header input targets ordinal columns; an empty import commits no rows.</summary>
    /// <param name="data">Input records.</param>
    /// <param name="count">Expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1,one\n2,two", 2)]
    [Arguments("", 0)]
    public async Task UsesOrdinalColumns(string data, int count)
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync(data, CsvFormat, "--no-header", CreateTarget, SchemaOption, "id INTEGER, label VARCHAR");
        var rows = await fixture.Connection.QuerySql(AllRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>Ordinal imports reject conversion failures only when explicitly requested.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOrdinalConversionErrors()
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync("bad\n1", CsvFormat, "--no-header", RejectOption, "1", CreateTarget, SchemaOption, IdSchema);
        var rows = await fixture.Connection.QuerySql(AllRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(fixture.Diagnostics.ToString().Contains("columns by ordinal", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>JSON skip applies to complete objects, and word identifiers retain connector punctuation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsJsonRecords()
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync("[{\"some_name\":1},{\"some_name\":2}]", "--json", SkipOption, "1", CreateTarget, SchemaOption, "some_name INTEGER");
        var rows = await fixture.Connection.QuerySql(AllRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["some_name"]).IsEqualTo(TwoRows);
    }

    /// <summary>JSON arrays and line records retain typed scalars, large integers and nested JSON text.</summary>
    /// <param name="format">Explicit format.</param>
    /// <param name="data">Objects in the selected framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("--json", "[{\"id\":9007199254740993,\"flag\":true,\"label\":\"x'\",\"payload\":{\"a\":1}}, {\"id\":2,\"flag\":false,\"label\":null,\"payload\":[1]}]")]
    [Arguments("--jsonlines", "{\"id\":9007199254740993,\"flag\":true,\"label\":\"x'\",\"payload\":{\"a\":1}}\n{\"id\":2,\"flag\":false,\"label\":null,\"payload\":[1]}")]
    public async Task ImportsJson(string format, string data)
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync(data, format, CreateTarget, SchemaOption, "id BIGINT, flag BOOLEAN, label VARCHAR, payload VARCHAR");
        var rows = await fixture.Connection.QuerySql("SELECT * FROM t ORDER BY id DESC", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["id"]).IsEqualTo(LargeInteger);
        await Assert.That((bool)rows[0]["flag"]!).IsTrue();
        await Assert.That(rows[0][LabelColumn]).IsEqualTo("x'");
        await Assert.That(rows[0]["payload"]).IsEqualTo("{\"a\":1}");
        await Assert.That(rows[1][LabelColumn]).IsNull();
    }

    /// <summary>JSON format mismatches and nonobject records fail atomically.</summary>
    /// <param name="format">Format.</param>
    /// <param name="data">Invalid source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("--json", "{}")]
    [Arguments("--json", "[{},1]")]
    [Arguments("--jsonlines", "[]")]
    [Arguments("--jsonlines", "{")]
    public async Task RejectsJsonShape(string format, string data)
    {
        await using var fixture = new ImportFixture();
        await Assert.That(async () => await fixture.LoadAsync(data, format, CreateTarget, SchemaOption, IdSchema)).Throws<Exception>();
        await Assert.That(fixture.Connection.InTransaction).IsFalse();
    }

    /// <summary>Fatal errors and cancellation never become rejected records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectPolicy()
    {
        await Assert.That(ShellImport.CanReject(1, new OverflowException())).IsTrue();
        await Assert.That(ShellImport.CanReject(1, new ArgumentException())).IsTrue();
        await Assert.That(ShellImport.CanReject(1, new FormatException())).IsTrue();
        await Assert.That(ShellImport.CanReject(1, new OperationCanceledException())).IsFalse();
        await Assert.That(ShellImport.CanReject(1, new IOException())).IsFalse();
    }

    /// <summary>Invalid options fail before opening files or changing transaction state.</summary>
    /// <param name="options">Space-separated invalid options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("--csv --json")]
    [Arguments("--csv --header --no-header")]
    [Arguments("--csv --create --append")]
    [Arguments("--csv --create")]
    [Arguments("--csv --schema id")]
    [Arguments("--csv --unknown")]
    [Arguments("--csx")]
    [Arguments("--jsox")]
    [Arguments("--jsonlinex")]
    [Arguments("--headex")]
    [Arguments("--no-headex")]
    [Arguments("--creatx")]
    [Arguments("--appenx")]
    [Arguments("--csv --skip -1")]
    [Arguments("--csv --reject-limit many")]
    [Arguments("--csv --delimiter xx")]
    [Arguments("--json --header")]
    [Arguments("--jsonlines --delimiter ;")]
    [Arguments("--json --nullvalue NULL")]
    public async Task RejectsInvalidOptions(string options)
    {
        await using var fixture = new ImportFixture();
        var split = options.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var args = new string[split.Length + TwoRows];
        split.CopyTo(args, 0);
        args[^TwoRows] = "missing-file";
        args[^1] = "t";
        await Assert.That(async () => await ShellImport.ExecuteAsync(fixture.Connection, args, fixture.Diagnostics, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(fixture.Connection.InTransaction).IsFalse();
    }

    /// <summary>Missing option values are invocation errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingValue()
    {
        await using var fixture = new ImportFixture();
        await Assert.That(async () => await ShellImport.ExecuteAsync(fixture.Connection, [CsvFormat, SkipOption], fixture.Diagnostics, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>A cancelled import cannot publish schema or rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsImport()
    {
        await using var fixture = new ImportFixture();
        await File.WriteAllTextAsync(fixture.Path, "id\n1");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await ShellImport.ExecuteAsync(fixture.Connection, [CsvFormat, fixture.Path, "t"], fixture.Diagnostics, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(fixture.Connection.InTransaction).IsFalse();
    }

    /// <summary>Header-selected inputs preserve defaults and generated columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesDefaultsAndGeneratedColumns()
    {
        await using var fixture = new ImportFixture();
        await fixture.LoadAsync("id\n3", CsvFormat, CreateTarget, SchemaOption, "id INTEGER, qty INTEGER DEFAULT 5, doubled INTEGER GENERATED ALWAYS AS (id * 2)");
        var rows = await fixture.Connection.QuerySql(AllRows, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["qty"]).IsEqualTo(DefaultQuantity);
        await Assert.That(rows[0]["doubled"]).IsEqualTo(GeneratedQuantity);
    }

    /// <summary>Unrepresentable target names fail before executing injected syntax.</summary>
    /// <param name="name">Invalid literal table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("bad name")]
    [Arguments("t;DROP TABLE t")]
    public async Task RejectsInvalidIdentifiers(string name)
    {
        await using var fixture = new ImportFixture();
        await File.WriteAllTextAsync(fixture.Path, "id\n1");
        await Assert.That(async () => await ShellImport.ExecuteAsync(
            fixture.Connection,
            [CsvFormat, CreateTarget, SchemaOption, IdSchema, fixture.Path, name],
            fixture.Diagnostics,
            CancellationToken.None)).Throws<FormatException>();
        await Assert.That(fixture.Connection.InTransaction).IsFalse();
    }

    /// <summary>Imported rows survive journal recovery and checkpoint reopen, while failed imports do not.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversImports(bool checkpoint)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "database.dbrx");
            var input = Path.Combine(directory.FullName, "input.csv");
            await using var diagnostics = new StringWriter();
            await File.WriteAllTextAsync(input, "id,text\n1,\"first\nsecond \"\"quoted\"\"\"");
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await using var connection = new DatabaseConnection(database);
                await ShellImport.ExecuteAsync(connection, [CsvFormat, CreateTarget, SchemaOption, "id INTEGER PRIMARY KEY, text VARCHAR", input, "t"], diagnostics, CancellationToken.None);
                await File.WriteAllTextAsync(input, "id,text\n2,good\n1,duplicate");
                await Assert.That(async () => await ShellImport.ExecuteAsync(connection, [CsvFormat, input, "t"], diagnostics, CancellationToken.None)).Throws<Exception>();
                if (checkpoint)
                {
                    await database.CheckpointAsync(CancellationToken.None);
                }
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await reopened.Current.QuerySql(AllRows, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["text"]).IsEqualTo("first\nsecond \"quoted\"");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Owns one input file and one import connection.</summary>
    private sealed class ImportFixture : IAsyncDisposable
    {
        /// <summary>Temporary input directory.</summary>
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

        /// <summary>Gets the input path.</summary>
        internal string Path => System.IO.Path.Combine(_directory.FullName, "input.txt");

        /// <summary>Gets the target connection.</summary>
        internal DatabaseConnection Connection { get; } = new(new Database());

        /// <summary>Gets captured diagnostics.</summary>
        internal StringWriter Diagnostics { get; } = new();

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await Connection.DisposeAsync();
            await Diagnostics.DisposeAsync();
            _directory.Delete(true);
        }

        /// <summary>Writes the supplied file and executes import options.</summary>
        /// <param name="text">Input file contents.</param>
        /// <param name="options">Import command options.</param>
        /// <returns>Import completion.</returns>
        internal async Task LoadAsync(string text, params string[] options)
        {
            await File.WriteAllTextAsync(Path, text);
            var args = new string[options.Length + TwoRows];
            options.CopyTo(args, 0);
            args[^TwoRows] = Path;
            args[^1] = "t";
            await ShellImport.ExecuteAsync(Connection, args, Diagnostics, CancellationToken.None);
        }
    }
}
