// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks persisted named-zone transitions and time zone version metadata.</summary>
public sealed class ZoneMetadataTemporalTests
{
    /// <summary>Materializes a gap, an overlap and the embedded rule-set version.</summary>
    private const string Create = "CREATE TABLE saved AS SELECT "
        + "timezone('America/New_York', TIMESTAMP '2024-03-10 02:30:00') AS gap, "
        + "timezone('America/New_York', TIMESTAMP '2024-11-03 01:30:00') AS fold, timezone_version() AS tz_release";

    /// <summary>Reads persisted values beside freshly computed values and version metadata.</summary>
    private const string Verify = "SELECT gap, fold, tz_release, timezone_version() AS current_release, "
        + "timezone('America/New_York', TIMESTAMP '2024-03-10 02:30:00') AS current_gap, "
        + "timezone('America/New_York', TIMESTAMP '2024-11-03 01:30:00') AS current_fold FROM saved";

    /// <summary>Retains materialized values through journal replay and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReopenAndRecomputeTransitions()
    {
        using var root = new TransferRoot();
        var path = root.Combine("zone-metadata.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync(Create, token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Compares stored values with fixed transition instants and current rule-set output.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        var gap = DateTimeOffset.Parse("2024-03-10T07:30:00+00:00", CultureInfo.InvariantCulture);
        var fold = DateTimeOffset.Parse("2024-11-03T06:30:00+00:00", CultureInfo.InvariantCulture);
        var row = await database.Current.QuerySql(Verify, CancellationToken.None).SingleAsync();
        await Assert.That(row["gap"]).IsEqualTo(gap);
        await Assert.That(row["fold"]).IsEqualTo(fold);
        await Assert.That(row["current_gap"]).IsEqualTo(gap);
        await Assert.That(row["current_fold"]).IsEqualTo(fold);
        await Assert.That(row["tz_release"]).IsEqualTo(SqlZoneRules.Version);
        await Assert.That(row["current_release"]).IsEqualTo(SqlZoneRules.Version);
        await Assert.That(SqlZoneRules.Version).IsNotEqualTo(string.Empty);
    }
}
