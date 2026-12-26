// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks the limits of the CSV reject tables.</summary>
public sealed class CsvRejectRetentionTests
{
    /// <summary>File of the unit checks.</summary>
    private const string FileName = "a.csv";

    /// <summary>Characters of a description with a one-character column and an INTEGER type.</summary>
    private const int DescriptionLength = 13;

    /// <summary>Large limit that a check does not reach.</summary>
    private const int Unreached = 100;

    /// <summary>A session keeps the last 10,000 rejects and counts the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsTheNewestRejects()
    {
        const int extra = 5;
        var content = new StringBuilder("id\n");
        for (var index = 0; index < SqlRejectStore.DefaultRejects + extra; index++)
        {
            _ = content.Append("x\n");
        }

        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), content.ToString());
        var rows = await CsvOptionFile.QueryAsync(root, $"SELECT * FROM read_csv('{CsvOptionFile.Name}', columns={{'id':'INTEGER'}}, ignore_errors=true, store_rejects=true)");
        await Assert.That(rows).IsEmpty();
        var stored = await TransferRoot.RowsAsync(root.Database.Current, "SELECT COUNT(*) AS n, MIN(record_number) AS a, MAX(record_number) AS b FROM reactivedb_rejects()");
        await Assert.That(stored[0]).IsEqualTo("n=Int64:10000;a=Int64:7;b=Int64:10006;");
        var scans = await TransferRoot.RowsAsync(root.Database.Current, "SELECT rejected_records AS r, stored_rejects AS s FROM reactivedb_reject_scans()");
        await Assert.That(string.Join('|', scans)).IsEqualTo("r=Int64:10005;s=Int32:10000;");
    }

    /// <summary>The limit of one file applies to the tables and the callback, and recovery continues.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileLimitStopsStoring()
    {
        const int byteLimit = 1024;
        const int expected = 2;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), "id\nx\ny\nz\n1\n");
        var reports = 0;
        var options = new FileQueryOptions(byteLimit) { CsvRejected = (_, _) => reports++ };
        const string sql = "SELECT * FROM read_csv('data.csv', columns={'id':'INTEGER'}, ignore_errors=true, store_rejects=true, rejects_limit=2)";
        await Assert.That(await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).CountAsync()).IsEqualTo(1);
        await Assert.That(reports).IsEqualTo(expected);
        var scans = await TransferRoot.RowsAsync(root.Database.Current, "SELECT rejected_records AS r, stored_rejects AS s FROM reactivedb_reject_scans()");
        await Assert.That(string.Join('|', scans)).IsEqualTo("r=Int64:3;s=Int32:2;");
    }

    /// <summary>A file disappears from the scan table with its last reject.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovesFilesWithoutRejects()
    {
        var store = new SqlRejectStore(1, Unreached);
        var query = store.BeginQuery();
        var first = Begin(query);
        var second = Begin(query);
        Reject(first, 1);
        Reject(second, 1);
        await Assert.That(ScanIds(store)).IsEqualTo("2");
        Reject(first, 1);
        await Assert.That(ScanIds(store)).IsEqualTo("1");
        await Assert.That(store.Rejects(CancellationToken.None).Length).IsEqualTo(1);
    }

    /// <summary>New file descriptions displace the oldest rejects within the character limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundsDescriptionCharacters()
    {
        const int capacity = (DescriptionLength * 2) + 1;
        const int several = 3;
        var store = new SqlRejectStore(Unreached, capacity);
        var query = store.BeginQuery();
        var first = Begin(query);
        var second = Begin(query);
        var third = Begin(query);
        await Assert.That(first.Characters).IsEqualTo(DescriptionLength);
        Reject(first, several);
        Reject(second, several);
        await Assert.That(ScanIds(store)).IsEqualTo("1,2");
        Reject(third, 1);
        await Assert.That(ScanIds(store)).IsEqualTo("2,3");
        await Assert.That(store.Rejects(CancellationToken.None).Length).IsEqualTo(several + 1);
        store.Clear();
        Reject(first, 1);
        Reject(second, 1);
        await Assert.That(ScanIds(store)).IsEqualTo("1,2");
    }

    /// <summary>A description that exceeds the whole limit is not stored and keeps the other files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsOversizedDescriptions()
    {
        var store = new SqlRejectStore(Unreached, DescriptionLength);
        var query = store.BeginQuery();
        Reject(Begin(query), 1);
        var wide = query.Begin(FileName, SqlFileOptions.Parse($"'{FileName}', nullstr='-'"), ["v"], ["INTEGER"]);
        Reject(wide, 1);
        await Assert.That(wide.Rejected).IsEqualTo(1);
        await Assert.That(ScanIds(store)).IsEqualTo("1");
    }

    /// <summary>A cancelled reader stops the copy of both tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationStopsTheCopy()
    {
        var store = new SqlRejectStore(1, Unreached);
        Reject(Begin(store.BeginQuery()), 1);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => store.Rejects(cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => store.Scans(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Starts a scan of one INTEGER column.</summary>
    /// <param name="query">Owning query.</param>
    /// <returns>New scan.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlRejectScan Begin(SqlRejectQuery query) => query.Begin(FileName, SqlFileOptions.Parse($"'{FileName}'"), ["v"], ["INTEGER"]);

    /// <summary>Stores conversion rejects.</summary>
    /// <param name="scan">Source.</param>
    /// <param name="count">Number of rejects.</param>
    private static void Reject(SqlRejectScan scan, int count)
    {
        for (var index = 1; index <= count; index++)
        {
            scan.Add(new(index, 1, CsvRejectReason.Conversion), true);
        }
    }

    /// <summary>Lists the numbers in the scan table.</summary>
    /// <param name="store">Reject store.</param>
    /// <returns>Comma-separated numbers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string ScanIds(SqlRejectStore store) => string.Join(',', store.Scans(CancellationToken.None).ConvertAll(static row => row[1]));
}
