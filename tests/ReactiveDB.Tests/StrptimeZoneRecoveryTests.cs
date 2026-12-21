// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable extended-range zoned timestamp parsing through CTAS.</summary>
public sealed class StrptimeZoneRecoveryTests
{
    /// <summary>BC and five-digit years retain microseconds and exact UTC instants after recovery.</summary>
    /// <param name="text">Timestamp text.</param>
    /// <param name="layout">Parsing layout.</param>
    /// <param name="instant">Expected UTC timestamp literal.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("0000-01-02 03:04:05.123456 +0230", "%Y-%m-%d %H:%M:%S.%f %z", "0001-01-02 00:34:05.123456+00 BC")]
    [Arguments("0000-01-02 03:04:05.123456 UTC", "%Y-%m-%d %H:%M:%S.%f %Z", "0001-01-02 03:04:05.123456+00 BC")]
    [Arguments("12000-01-02 03:04:05.123456 +0230", "%Y-%m-%d %H:%M:%S.%f %z", "12000-01-02 00:34:05.123456+00")]
    [Arguments("12000-01-02 03:04:05.123456 UTC", "%Y-%m-%d %H:%M:%S.%f %Z", "12000-01-02 03:04:05.123456+00")]
    public async Task RecoversZonedExtendedTimestamp(string text, string layout, string instant)
    {
        using var root = new TransferRoot();
        var path = root.Combine("parsed-zone.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE seed (id INTEGER)", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE parsed AS SELECT strptime('{text}', '{layout}') AS stamp", token);
            await VerifyAsync(database.Current, instant);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current, instant);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current, instant);
    }

    /// <summary>Checks stored zoned metadata and exact microsecond instant equality.</summary>
    /// <param name="snapshot">Snapshot containing the materialized timestamp.</param>
    /// <param name="instant">Expected UTC literal.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, string instant)
    {
        var descriptor = await snapshot.QuerySql("DESCRIBE parsed", CancellationToken.None).SingleAsync();
        await Assert.That(descriptor["column_type"]).IsEqualTo("TIMESTAMP WITH TIME ZONE");
        var row = await snapshot.QuerySql($"SELECT stamp = TIMESTAMPTZ '{instant}' AS same FROM parsed", CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["same"]!).IsTrue();
    }
}
