// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reproducible CSV dialect and schema discovery.</summary>
public sealed class CsvSniffTests
{
    /// <summary>Reader path.</summary>
    private const string Input = "'rows.csv'";

    /// <summary>Physical file.</summary>
    private const string FileName = "rows.csv";

    /// <summary>A detected invocation uses fixed types and preserves SQL literal escaping.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DetectedInvocationRoundTrips()
    {
        using var root = new TransferRoot();
        const string content = "id;label\n1;'can''t'\n2;'ok'\n";
        await File.WriteAllTextAsync(root.Combine(FileName), content);
        await using var stream = File.OpenRead(root.Combine(FileName));
        var sniff = await stream.SniffCsvAsync(Input, CancellationToken.None);
        await Assert.That(sniff.Delimiter).IsEqualTo(';');
        await Assert.That(sniff.Quote).IsEqualTo('\'');
        await Assert.That(sniff.Escape).IsEqualTo('\'');
        await Assert.That(sniff.Header).IsTrue();
        await Assert.That(sniff.Columns["id"]).IsEqualTo("BIGINT");
        await Assert.That(sniff.Columns["label"]).IsEqualTo("VARCHAR");
        await Assert.That(stream.CanRead).IsTrue();
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT * FROM {sniff.ReaderInvocation}", CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["label"]).IsEqualTo("can't");
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
    }

    /// <summary>Explicit settings independently constrain inference and retained policies survive emission.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitOptionsRemainReproducible()
    {
        using var root = new TransferRoot();
        const string content = "discard\n1|NULL\n2|yes\n";
        await File.WriteAllTextAsync(root.Combine(FileName), content);
        await using var stream = File.OpenRead(root.Combine(FileName));
        const string arguments = "'rows.csv', sep='|', header=false, skip=1, names=['key','value'], types={'key':'INTEGER'}, nullstr='NULL', auto_type_candidates=['BIGINT','VARCHAR']";
        var sniff = await stream.SniffCsvAsync(arguments, CancellationToken.None);
        await Assert.That(sniff.Header).IsFalse();
        await Assert.That(sniff.Columns["key"]).IsEqualTo("INTEGER");
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT * FROM {sniff.ReaderInvocation}", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["value"]).IsNull();
        await Assert.That(rows[1]["value"]).IsEqualTo("yes");
    }

    /// <summary>Empty and declared inputs return stable schemas, and explicit detection disabling is respected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndDeclaredSchemas()
    {
        await using var empty = new MemoryStream();
        var sniff = await empty.SniffCsvAsync("'empty.csv'", CancellationToken.None);
        await Assert.That(sniff.Columns.Count).IsEqualTo(0);
        await Assert.That(sniff.Delimiter).IsEqualTo(',');
        await using var declared = new MemoryStream();
        var fixedSchema = await declared.SniffCsvAsync("'empty.csv', auto_detect=false, columns={'a''b':'INTEGER'}, quote='\"', escape='\\'", CancellationToken.None);
        await Assert.That(fixedSchema.Columns["a'b"]).IsEqualTo("INTEGER");
        await Assert.That(fixedSchema.ReaderInvocation.Contains("'a''b':'INTEGER'", StringComparison.Ordinal)).IsTrue();
        await Assert.That(fixedSchema.Escape).IsEqualTo('\\');
    }

    /// <summary>Cancellation and invalid SQL options fail without transferring stream ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesAndCancels()
    {
        await using var stream = new MemoryStream();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(async () => await stream.SniffCsvAsync(Input, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await stream.SniffCsvAsync("'rows.csv', unknown=true", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await stream.SniffCsvAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await ((Stream)null!).SniffCsvAsync(Input, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
