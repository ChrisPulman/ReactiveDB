// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Automatic CSV reader query coverage.</summary>
public sealed class CsvAutoQueryTests
{
    /// <summary>Reader-bound query.</summary>
    private const string Query = "SELECT * FROM read_csv_auto('input')";

    /// <summary>Detects common separators and preserves typed null values.</summary>
    /// <param name="separator">Dialect delimiter.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(",")]
    [Arguments(";")]
    [Arguments("|")]
    [Arguments("\t")]
    public async Task DetectsDialect(string separator)
    {
        using var reader = new StringReader($"id{separator}name\n1{separator}a\n2{separator}\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture), ["name"] = static value => value };
        var rows = await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["name"]).IsNull();
    }

    /// <summary>Reads synthetic headers and quote styles.</summary>
    /// <param name="text">CSV text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1,a\n")]
    [Arguments("'id','name'\n1,'a'\n")]
    [Arguments("\"id\",\"name\"\n1,\"a\"\n")]
    [Arguments("id,name\n1,a")]
    [Arguments("id,name\n1,'a'\n")]

    [Arguments("id,name")]
    [Arguments("")]
    public async Task HeaderVariants(string text)
    {
        using var reader = new StringReader(text);
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => value, ["name"] = static value => value };
        var rows = await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(text.Contains('1') ? 1 : 0);
    }

    /// <summary>Rejects unsupported bindings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidBinding()
    {
        using var reader = new StringReader(string.Empty);
        var schema = new Dictionary<string, Func<string, object?>>();
        await Assert.That(() => reader.QueryCsvAutoAsync("SELECT * FROM elsewhere", schema, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('path')", schema, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => reader.QueryCsvAutoAsync(null!, schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => reader.QueryCsvAutoAsync("x", null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => CsvQueryExtensions.QueryCsvAutoAsync(null!, "x", schema, CancellationToken.None)).Throws<ArgumentNullException>();
        schema.Add(string.Empty, static value => value);
        await Assert.That(() => reader.QueryCsvAutoAsync("x", schema, CancellationToken.None)).Throws<ArgumentException>();
        schema.Clear();
        schema.Add("x", null!);
        await Assert.That(() => reader.QueryCsvAutoAsync("x", schema, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects first records beyond the sample bound.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OversizedRecord()
    {
        const int sampleLimit = 65_536;
        using var reader = new StringReader(new string('x', sampleLimit));
        var schema = new Dictionary<string, Func<string, object?>> { ["x"] = static value => value };
        await Assert.That(async () => await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Replays fragmented nonseekable input beyond the sample.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FragmentedReplay()
    {
        const int rowCount = 40_000;
        using var reader = new FragmentedReader($"x\n{string.Concat(Enumerable.Repeat("a\n", rowCount))}");
        var schema = new Dictionary<string, Func<string, object?>> { ["x"] = static value => value };
        var rows = await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(reader.Read()).IsEqualTo(-1);
    }

    /// <summary>Disposes replay when the caller stops enumeration early.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StopsEarly()
    {
        using var reader = new StringReader("x\na\nb\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["x"] = static value => value };
        var rows = await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).Take(1).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(reader.Peek()).IsEqualTo(-1);
    }

    /// <summary>Combines query and enumeration cancellation lifetimes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LinkedCancellation()
    {
        using var queryCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        using var reader = new StringReader("x\na\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["x"] = static value => value };
        var query = reader.QueryCsvAutoAsync(Query, schema, queryCancellation.Token);
        await using var cursor = query.GetAsyncEnumerator(enumerationCancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
    }

    /// <summary>Keeps apostrophes inside unquoted fields literal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LiteralApostrophe()
    {
        using var reader = new StringReader("O'Brien;42\nSmith;43\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["name"] = static value => value, ["id"] = static value => value };
        var rows = await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["name"]).IsEqualTo("O'Brien");
        await Assert.That(rows[0]["id"]).IsEqualTo("42");
    }

    /// <summary>Retains doubled quotes, embedded commas and embedded newlines during sniffing.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EscapedMultilineField()
    {
        using var reader = new StringReader("\"a\"\"b,c,d\nnext\";42\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["name"] = static value => value, ["id"] = static value => value };
        var rows = await reader.QueryCsvAutoAsync(Query, schema, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("a\"b,c,d\nnext");
        await Assert.That(rows[0]["id"]).IsEqualTo("42");
    }

    /// <summary>Provides short reads without seek support.</summary>
    /// <param name="text">Source text.</param>
    private sealed class FragmentedReader(string text) : StringReader(text)
    {
        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            const int fragmentSize = 127;
            return base.ReadAsync(buffer[..Math.Min(buffer.Length, fragmentSize)], cancellationToken);
        }
    }
}
