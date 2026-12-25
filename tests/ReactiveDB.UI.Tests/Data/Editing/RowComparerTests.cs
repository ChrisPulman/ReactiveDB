// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Checks comparisons of rows between states, sources and files.</summary>
public sealed class RowComparerTests
{
    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Column with ordinary values.</summary>
    private const string Note = "note";

    /// <summary>Columns of the usual table.</summary>
    private const string ItemColumns = "id INTEGER!;note VARCHAR";

    /// <summary>Name of the usual table.</summary>
    private const string Items = "items";

    /// <summary>Name of a file with items.</summary>
    private const string ItemFile = "items.csv";

    /// <summary>Type of a date with a time.</summary>
    private const string Moment = "TIMESTAMP";

    /// <summary>First UUID, whose last part is the largest.</summary>
    private const string FirstUuid = "00000000-0000-1000-8000-00000000000f";

    /// <summary>Second UUID, whose third part is the smallest.</summary>
    private const string SecondUuid = "00000001-0000-0000-8000-00000000000a";

    /// <summary>Third UUID.</summary>
    private const string ThirdUuid = "ffffffff-0000-4000-8000-000000000001";

    /// <summary>Text that languages, versions and settings order differently. The last two change places when UTF-16 units are compared.</summary>
    private static readonly string[] Words =
        [string.Empty, " x", "-", "A", "Z", "_", "a", "a b", "a-b", "aB", "a_b", "ab", "b", "co-op", "coop", "z", "\u00c4", "\u00e4", "\u00e9", "\uff5a", "\U0001f600"];

    /// <summary>Usual table.</summary>
    private static readonly TableModel ItemTable = TestTable.Create(Items, ItemColumns, Id);

    /// <summary>Lists the relational sources available on this computer.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => RelationalSource.Names();

    /// <summary>Two states of one table give the added, removed and changed rows with the changed columns, and the numbers.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task StatesAreCompared()
    {
        await using var source = await NativeSource.OpenAsync(
            false,
            "CREATE TABLE items (id INTEGER PRIMARY KEY, note VARCHAR, tags INTEGER[], price DECIMAL(9,2)); INSERT INTO items SELECT i, 'n' || i, [i, 2], i * 1 FROM generate_series(1, 9) AS t(i)");
        var table = TestTable.Create(Items, $"{ItemColumns};tags INTEGER[];price DECIMAL(9,2)", Id, "main");
        var before = source.Current;
        _ = await source.ExecuteAsync("UPDATE items SET note = NULL, tags = [2, 2] WHERE id = 1");
        _ = await source.ExecuteAsync("UPDATE items SET price = 2.01 WHERE id = 2");
        _ = await source.ExecuteAsync("DELETE FROM items WHERE id IN (3, 9)");
        _ = await source.ExecuteAsync("INSERT INTO items VALUES (0, '', [], 0), (12, 'new', NULL, NULL)");
        using var comparer = new RowComparer(Comparison.Side(before, table), Comparison.Side(source.Current, table));
        var differences = await Comparison.ListAsync(comparer);
        await Assert.That(TestRows.Generate(differences.Count, ";", index => TestRows.Text(differences[index].Left)))
            .IsEqualTo("missing;1|n1|[1, 2]|1.00;2|n2|[2, 2]|2.00;3|n3|[3, 2]|3.00;9|n9|[9, 2]|9.00;missing");
        await Assert.That(await Comparison.TextAsync(Comparison.Side(before, table), Comparison.Side(source.Current, table)))
            .IsEqualTo("0 added; 1 changed note,tags; 2 changed price; 3 removed; 9 removed; 12 added");
        await Assert.That(Comparison.Text(comparer.Counts.Value)).IsEqualTo("9 and 9: 2 added, 2 removed, 2 changed, 5 same");
        await Assert.That(await Comparison.TextAsync(Comparison.Side(before, table), Comparison.Side(before, table))).IsEqualTo(string.Empty);
    }

    /// <summary>Text keys are compared correctly although the servers order text by a language.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task TextKeysNeedNoCommonCollation(string name)
    {
        await using var source = await RelationalSource.OpenAsync(name);
        await using var native = await NativeSource.OpenAsync(false, "CREATE TABLE words (word VARCHAR PRIMARY KEY, n INTEGER)");
        var type = name switch
        {
            Servers.MySql => "VARCHAR(40) CHARACTER SET utf8mb4 COLLATE utf8mb4_nopad_bin",
            Servers.SqlServer => "NVARCHAR(40) COLLATE Latin1_General_100_BIN2",
            _ => "VARCHAR(40)",
        };
        _ = await source.ExecuteAsync($"CREATE TABLE @@words (word {type} NOT NULL PRIMARY KEY, n INTEGER)");
        var left = TestTable.Create("words", "word VARCHAR!;n INTEGER", "word");
        var right = TestTable.Create("words", $"word {(name is Servers.SqlServer ? "nvarchar(40)" : "VARCHAR(40)")}!;n INTEGER", "word", source.Schema);
        var inserts = Array.ConvertAll(Words, static text => Change.With(Change.Insert("n=1"), "word", text));
        _ = await Editor(native).ApplyAsync(left, inserts, CancellationToken.None);
        _ = await new ServerRowEditor(source.Database, source.Provider, source.Dialect, ProviderCell.Read).ApplyAsync(right, inserts, CancellationToken.None);
        await Assert.That(await Comparison.TextAsync(Comparison.Side(native.Current, left), Comparison.Side(source, right))).IsEqualTo(string.Empty);
        _ = await source.ExecuteAsync("UPDATE @@words SET n = 2 WHERE word IN ('_', '\U0001f600')");
        _ = await source.ExecuteAsync("DELETE FROM @@words WHERE word = 'a-b'");
        _ = await native.ExecuteAsync("DELETE FROM words WHERE word = '\uff5a'");
        await Assert.That(await Comparison.TextAsync(Comparison.Side(native.Current, left), Comparison.Side(source, right)))
            .IsEqualTo("_ changed n; a-b removed; \uff5a added; \U0001f600 changed n");
        await Assert.That(await Comparison.TextAsync(Comparison.Side(source, right), Comparison.Side(source, right))).IsEqualTo(string.Empty);
    }

    /// <summary>UUID, date, time and number keys match between sources that store and order them differently.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task TypedKeysMatch(string name)
    {
        await using var source = await RelationalSource.OpenAsync(name);
        await using var native = await NativeSource.OpenAsync(false, string.Empty);
        var isServer = source.Provider != ProviderDialect.Sqlite;
        var moment = name switch
        {
            Servers.MySql => "DATETIME(6)",
            Servers.SqlServer => "datetime2(6)",
            _ => Moment,
        };
        var identifier = name is Servers.SqlServer ? "uniqueidentifier" : "UUID";
        (string Native, string Server, string[] Values)[] cases =
        [
            ("UUID", isServer ? identifier : "TEXT", [FirstUuid, SecondUuid, ThirdUuid]),
            ("DATE", isServer ? "DATE" : "TEXT", ["1969-12-31", "2024-02-29", "2024-10-01"]),
            (Moment, isServer ? moment : "TEXT", ["2024-01-02 00:00:00", "2024-01-02 03:04:05.6", "2024-01-10 00:00:00"]),
            ("INTEGER", "DECIMAL(20,3)", ["-10", "9", "10"]),
            ("DECIMAL(30,2)", isServer ? "DECIMAL(30,2)" : "INTEGER", ["-1", "9007199254740992", "9007199254740993"]),
        ];
        if (!isServer)
        {
            // SQLite keeps the declared type but returns text.
            cases = [.. cases, ("UUID", "UUID", cases[0].Values), ("DATE", "DATE", cases[1].Values), (Moment, moment, cases[2].Values)];
        }

        foreach (var (left, right, values) in cases)
        {
            _ = await native.ExecuteAsync($"CREATE TABLE keyed (id {left} PRIMARY KEY, note VARCHAR)");
            _ = await source.ExecuteAsync($"CREATE TABLE @@keyed (id {right} NOT NULL, note VARCHAR(20), PRIMARY KEY (id))");
            foreach (var value in values)
            {
                _ = await native.ExecuteAsync($"INSERT INTO keyed VALUES ('{value}', 'x')");
                _ = await source.ExecuteAsync($"INSERT INTO @@keyed VALUES ('{value}', 'x')");
            }

            var ours = TestTable.Create("keyed", $"id {left}!;note VARCHAR", Id);
            var theirs = TestTable.Create("keyed", $"id {right}!;note VARCHAR(20)", Id, source.Schema);
            await Assert.That(await Comparison.TextAsync(Comparison.Side(native.Current, ours), Comparison.Side(source, theirs))).IsEqualTo(string.Empty);
            _ = await source.ExecuteAsync($"DELETE FROM @@keyed WHERE id = '{values[1]}'");
            var text = await Comparison.TextAsync(Comparison.Side(source, theirs), Comparison.Side(native.Current, ours));
            await Assert.That(text).EndsWith(" added");
            await Assert.That(text).DoesNotContain(";");
            _ = await native.ExecuteAsync("DROP TABLE keyed");
            _ = await source.ExecuteAsync("DROP TABLE @@keyed");
        }
    }

    /// <summary>The differences become changes that make either side equal to the other, also between sources with other types.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task DifferencesBecomeChanges(string name)
    {
        await using var source = await RelationalSource.OpenAsync(name);
        await using var native = await NativeSource.OpenAsync(
            false,
            "CREATE TABLE items (id INTEGER PRIMARY KEY, note VARCHAR, price DECIMAL(9,2), day DATE, flag BOOLEAN);"
            + "INSERT INTO items VALUES (1, 'a', 1.5, '2024-01-02', true), (2, NULL, NULL, NULL, false), (3, 'c', -7, '1999-12-31', NULL), (5, 'e', 0, NULL, true)");
        var flag = name switch
        {
            Servers.MySql => "tinyint(1)",
            Servers.SqlServer => "bit",
            _ => "BOOLEAN",
        };
        var types = (Price: "NUMERIC(12,4)", Flag: flag);
        _ = await source.ExecuteAsync($"CREATE TABLE @@items (id BIGINT NOT NULL PRIMARY KEY, note VARCHAR(20), price {types.Price}, day DATE, flag {types.Flag})");
        _ = await source.ExecuteAsync("INSERT INTO @@items VALUES (1, 'b', 1.5, '2024-01-03', true), (3, 'c', -7, '1999-12-31', NULL), (4, 'd', 2.25, '2030-06-07', false)");
        var ours = TestTable.Create(Items, $"{ItemColumns};price DECIMAL(9,2);day DATE;flag BOOLEAN", Id);
        var theirs = TestTable.Create(Items, $"id BIGINT!;note VARCHAR(20);price {types.Price};day DATE;flag {types.Flag}", Id, source.Schema);
        await Assert.That(await Comparison.TextAsync(Comparison.Side(native.Current, ours), Comparison.Side(source, theirs)))
            .IsEqualTo("1 changed note,day; 2 removed; 4 added; 5 removed");
        var start = native.Current;
        using var comparer = new RowComparer(Comparison.Side(start, ours), Comparison.Side(source, theirs));
        var differences = await Comparison.ListAsync(comparer);
        var toOurs = new DifferenceChanges(comparer, ours, false);
        _ = await Editor(native).ApplyAsync(ours, differences.ConvertAll(toOurs.Convert), CancellationToken.None);
        await Assert.That(await Comparison.TextAsync(Comparison.Side(native.Current, ours), Comparison.Side(source, theirs))).IsEqualTo(string.Empty);
        var toTheirs = new DifferenceChanges(comparer, theirs, true);
        _ = await new ServerRowEditor(source.Database, source.Provider, source.Dialect, ProviderCell.Read).ApplyAsync(theirs, differences.ConvertAll(toTheirs.Convert), CancellationToken.None);
        await Assert.That(await Comparison.TextAsync(Comparison.Side(start, ours), Comparison.Side(source, theirs))).IsEqualTo(string.Empty);
    }

    /// <summary>A file is compared with a table by a chosen key, and columns of only one side are listed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FilesAreCompared()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File(ItemFile), "Id,extra,note\n10,x,ten\n9,y,nine\n2,z,two\n");
        await using var session = await FileSession.OpenAsync(directory.File(ItemFile), CancellationToken.None);
        await using var native = await NativeSource.OpenAsync(false, "CREATE TABLE items (id INTEGER PRIMARY KEY, note VARCHAR); INSERT INTO items VALUES (2, 'two'), (9, 'NINE'), (11, 'eleven')");
        var file = CompareSide.FromQuery(
            "the file",
            TestTable.Create(ItemFile, "Id BIGINT;extra VARCHAR;note VARCHAR", string.Empty),
            session.Dialect,
            null,
            session.ExecuteAsync);
        var table = Comparison.Side(native.Current, ItemTable);
        await Assert.That(await Comparison.TextAsync(file, table)).IsEqualTo("9 changed note; 10 removed; 11 added");
        await Assert.That(await Comparison.TextAsync(file, table, Note)).IsEqualTo("9 added; 11 added; 9 removed; 10 removed");
        using var comparer = new RowComparer(file, table);
        await Assert.That(string.Join(',', comparer.Unmatched(true))).IsEqualTo("extra");
        await Assert.That(comparer.Unmatched(false)).IsEmpty();
        var numbered = RowIdentity.Prepare(TestTable.Create(Items, ItemColumns, string.Empty), ProviderDialect.Sqlite);
        await Assert.That(numbered.RowKey).IsNotEmpty();
        using var numbers = new RowComparer(Comparison.Side("the numbered rows", numbered, 0, static _ => []), table, [Id]);
        await Assert.That(numbers.Unmatched(true)).IsEmpty();
    }

    /// <summary>A binary value equals the text that an export writes for it, so an imported file has no differences that nobody can see.</summary>
    /// <param name="text">Text on the other side.</param>
    /// <param name="isEqual">Whether both mean the same.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("0x00FF", true)]
    [Arguments("0x00ff", true)]
    [Arguments("0x00FE", false)]
    [Arguments("0x00FFFF", false)]
    [Arguments("1000FF", false)]
    [Arguments("", false)]
    public async Task TextMeansItsBytes(string text, bool isEqual)
    {
        byte[] bytes = [0, byte.MaxValue];
        await Assert.That(ValueComparer.Equivalent(text, bytes)).IsEqualTo(isEqual);
        await Assert.That(ValueComparer.Equivalent(bytes, text)).IsEqualTo(isEqual);
    }

    /// <summary>Keys that are missing, repeated, out of order or of another kind stop the comparison with a plain reason.</summary>
    /// <param name="left">Keys of the left side.</param>
    /// <param name="right">Keys of the right side.</param>
    /// <param name="message">Start of the reason.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("1;NULL", "1;2", "A row in the left side has no value in 'id'.")]
    [Arguments("1;2", "1;1", "Several rows in the right side have the key '1'.")]
    [Arguments("1;10;9", "1", "the left side returned '9' after '10'")]
    [Arguments("1", "a", "'id' has another type in the left side than in the right side")]
    public async Task UnusableKeysAreExplained(string left, string right, string message)
    {
        using var comparer = new RowComparer(Side("the left side", left), Side("the right side", right));
        var error = await Assert.That(() => Comparison.ListAsync(comparer)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).StartsWith(message);

        static CompareSide Side(string label, string keys)
        {
            var rows = Array.ConvertAll(keys.Split(';'), static key => SessionReader.Row($"{key}|x"));
            return Comparison.Side(label, ItemTable, rows.Length, index => rows[index]);
        }
    }

    /// <summary>Relations without a key, or without a chosen column, are refused.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task KeysAreRequired()
    {
        var table = TestTable.Create(Items, ItemColumns, string.Empty);
        var side = Comparison.Side("the side", table, 0, static _ => []);
        await Assert.That(() => new RowComparer(side, side)).Throws<InvalidOperationException>().WithMessage("Neither relation has a key. Choose the columns that identify a row.");
        await Assert.That(() => new RowComparer(side, side, ["other"])).Throws<InvalidOperationException>().WithMessage("Only one of the relations has the key column 'other'.");
    }

    /// <summary>A million rows on each side are compared without keeping them, with progress.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [NotInParallel]
    public async Task LargeRelationsNeedLittleMemory()
    {
        const int Count = 1_000_000;
        const int Distance = 250_000;
        const long Limit = 32 << 20;
        var reports = 0;
        using var comparer = new RowComparer(Comparison.Side("left", ItemTable, Count, static index => Row(index)), Comparison.Side("right", ItemTable, Count, Right));
        using var subscription = comparer.Counts.Subscribe(new CallbackObserver<CompareCounts>(_ => reports++));
        var start = GC.GetTotalMemory(true);
        var largest = 0L;
        await foreach (var difference in comparer.CompareAsync(CancellationToken.None))
        {
            largest = Math.Max(largest, GC.GetTotalMemory(true) - start);
            await Assert.That(difference.Kind).IsEqualTo(DifferenceKind.Changed);
        }

        await Assert.That(Comparison.Text(comparer.Counts.Value)).IsEqualTo("1000000 and 1000000: 0 added, 0 removed, 4 changed, 999996 same");
        await Assert.That(reports).IsGreaterThan(Count / Distance);
        await Assert.That(largest).IsLessThan(Limit);

        static object?[] Row(int index) => [index, string.Create(CultureInfo.InvariantCulture, $"note {index}")];

        static object?[] Right(int index) => index % Distance == 0 ? [index, "other"] : Row(index);
    }

    /// <summary>Cancelling stops a comparison between two differences and within equal rows.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ComparisonsStop()
    {
        using var stop = new CancellationTokenSource();
        var side = Comparison.Side("the side", ItemTable, int.MaxValue, static index => [index, null]);
        using var comparer = new RowComparer(side, side);
        using var subscription = comparer.Counts.Subscribe(new CallbackObserver<CompareCounts>(counts =>
        {
            if (counts.Left != 0)
            {
                stop.Cancel();
            }
        }));
        await Assert.That(async () =>
        {
            await foreach (var difference in comparer.CompareAsync(stop.Token))
            {
                Assert.Fail($"{difference.Kind} was not expected.");
            }
        }).Throws<OperationCanceledException>();
    }

    /// <summary>Keys of every kind have one order.</summary>
    /// <param name="values">Types and values in ascending order.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("BOOLEAN=false;INTEGER=1;DECIMAL(5,1)=1.5;DOUBLE=2;BIGINT=3;HUGEINT=9007199254740992;UHUGEINT=9007199254740993")]
    [Arguments("HUGEINT=-170141183460469231731687303715884105727;HUGEINT=170141183460469231731687303715884105726;HUGEINT=170141183460469231731687303715884105727")]
    [Arguments("BLOB=0x;BLOB=0x01;BLOB=0x0100;BLOB=0xff")]
    [Arguments("DATE=1999-01-01;TIMESTAMP=1999-01-01 00:00:01;TIMESTAMPTZ=1999-01-01 01:00:02+01:00;DATE=1999-01-02")]
    [Arguments("TIME=01:00:00;TIME=01:00:00.5;TIME=02:00:00")]
    [Arguments($"UUID={FirstUuid};UUID={SecondUuid};UUID={ThirdUuid}")]
    public async Task KeysHaveOneOrder(string values)
    {
        var ordered = Array.ConvertAll(values.Split(';'), static part => Value(part.Split('=')));
        for (var index = 1; index < ordered.Length; index++)
        {
            await CheckAsync(ordered[index - 1], ordered[index]);
        }

        for (var index = 1; index < Words.Length; index++)
        {
            await CheckAsync(Words[index - 1], Words[index]);
        }

        static object Value(string[] part) => KeyValue.Normalize(ValueParser.Parse(part[^1], ColumnFormats.For(null, part[0])).Value!);

        static async Task CheckAsync(object smaller, object larger)
        {
            await Assert.That(KeyValue.Fit(smaller, larger)).IsTrue();
            await Assert.That(KeyValue.Compare(smaller, larger)).IsNegative();
            var reverse = KeyValue.Compare(larger, smaller);
            await Assert.That(reverse).IsPositive();
            await Assert.That(KeyValue.Compare(larger, larger)).IsEqualTo(0);
        }
    }

    /// <summary>Creates an editor for a ReactiveDB database.</summary>
    /// <param name="source">Database.</param>
    /// <returns>The editor.</returns>
    private static NativeRowEditor Editor(NativeSource source) => new(source.WriteAsync, SqlDialects.Native);
}
