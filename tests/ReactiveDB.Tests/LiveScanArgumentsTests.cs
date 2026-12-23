// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager live-scan argument validation before provider access.</summary>
public sealed class LiveScanArgumentsTests
{
    /// <summary>Rejects null database and projector arguments across every provider.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublicNullArgumentsAreRejected()
    {
        var db = new RelationalDatabase(static () => new RecordingConnection());
        var options = new RelationalScan();
        await Assert.That(() => SqliteLive.ScanAsync(null!, "t", "main", options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => PostgreSqlLive.ScanAsync(null!, "t", "public", options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => MySqlLive.ScanAsync(null!, "t", null, options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqlServerLive.ScanAsync(null!, "t", "dbo", options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteLive.ScanAsync<int>(db, "t", "main", options, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => PostgreSqlLive.ScanAsync<int>(db, "t", "public", options, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => MySqlLive.ScanAsync<int>(db, "t", null, options, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => SqlServerLive.ScanAsync<int>(db, "t", "dbo", options, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects null options, mandatory lists, and list entries.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullOptionsAndEntriesAreRejected()
    {
        RelationalScan[] invalid =
        [
            null!,
            new() { Filters = null! },
            new() { OrderBy = null! },
            new() { Columns = [null!] },
            new() { Filters = [null!] },
            new() { OrderBy = [null!] },
        ];
        foreach (var dialect in Enum.GetValues<RelationalDialect>())
        {
            foreach (var options in invalid)
            {
                await Assert.That(() => RelationalScanSql.Build(dialect, "t", "s", options)).Throws<ArgumentNullException>();
            }
        }
    }

    /// <summary>Rejects invalid paging ranges and unknown comparisons in every dialect.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidRangesAndEnumsAreRejected()
    {
        const int unknown = 99;
        RelationalScan[] invalid =
        [
            new() { Offset = -1 },
            new() { Limit = 0 },
            new() { Limit = -1 },
            new() { Filters = [new("id", (RelationalComparison)unknown, 1)] },
        ];
        foreach (var dialect in Enum.GetValues<RelationalDialect>())
        {
            foreach (var options in invalid)
            {
                await Assert.That(() => RelationalScanSql.Build(dialect, "t", "s", options)).Throws<ArgumentOutOfRangeException>();
            }

            await Assert.That(() => RelationalScanSql.Build(dialect, "t", "s", new() { Offset = 1 })).Throws<ArgumentException>();
        }
    }
}
