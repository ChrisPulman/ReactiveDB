// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks opt-in CSV dictionary mapping.</summary>
public sealed class CsvDictionariesTests
{
    /// <summary>Checks dialect, ordered export and null preservation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoundTrip()
    {
        CsvOptions options = new(';', '\'');
        using var reader = new StringReader("a;b\n'x;y';\n");
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var rows = await CsvDictionaries.ReadAsync(reader, options, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(rows[0]["a"]).IsEqualTo("x;y");
        await Assert.That(rows[0]["b"]).IsNull();
        await using var writer = new StringWriter();
        await Assert.That(await CsvDictionaries.WriteAsync(rows.ToAsyncEnumerable(), ["b", "a"], writer, options, operation.Token)).IsEqualTo(1L);
        await Assert.That(writer.ToString()).IsEqualTo("b;a\n;'x;y'\n");
    }

    /// <summary>Checks invalid header names and widths.</summary>
    /// <param name="csv">Invalid input.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("a;a\n")]
    [Arguments(";b\n")]
    [Arguments("'';b\n")]
    [Arguments("a;b\nx\n")]
    [Arguments("a;b\nx;y;z\n")]
    public async Task Invalid(string csv)
    {
        using var reader = new StringReader(csv);
        await Assert.That(async () => await CsvDictionaries.ReadAsync(reader, new(';', '\''), CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks empty streams.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Empty()
    {
        using var reader = new StringReader(string.Empty);
        await Assert.That((await CsvDictionaries.ReadAsync(reader, CsvOptions.Default, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
    }

    /// <summary>Checks invalid export shapes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidExport()
    {
        await using var writer = new StringWriter();
        IReadOnlyDictionary<string, string?>[] wide = [new Dictionary<string, string?> { ["a"] = "x", ["b"] = "y" }];
        IReadOnlyDictionary<string, string?>[] wrong = [new Dictionary<string, string?> { ["b"] = "x" }];
        await Assert.That(async () =>
            await CsvDictionaries.WriteAsync(wide.ToAsyncEnumerable(), ["a"], writer, CsvOptions.Default, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () =>
            await CsvDictionaries.WriteAsync(wrong.ToAsyncEnumerable(), ["a"], writer, CsvOptions.Default, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () =>
            await CsvDictionaries.WriteAsync(wrong.ToAsyncEnumerable(), [], writer, CsvOptions.Default, CancellationToken.None)).Throws<ArgumentException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () =>
            await CsvDictionaries.WriteAsync(wrong.ToAsyncEnumerable(), ["a"], writer, CsvOptions.Default, cancellation.Token)).Throws<OperationCanceledException>();
    }
}
