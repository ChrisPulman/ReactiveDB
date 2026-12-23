// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager order-descriptor validation for bounded live scans.</summary>
public sealed class LiveScanSeekOrderValidationTests
{
    /// <summary>Rejects malformed ordering before any provider connection is requested.</summary>
    /// <param name="scenario">Malformed order scenario.</param>
    /// <param name="before">Whether the seek bound is before rather than after.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(3, false)]
    [Arguments(4, false)]
    [Arguments(0, true)]
    [Arguments(1, true)]
    [Arguments(2, true)]
    [Arguments(3, true)]
    [Arguments(4, true)]
    public async Task MalformedOrdersFailBeforeOpeningProvider(int scenario, bool before)
    {
        const int duplicate = 2;
        const int blank = 3;
        IReadOnlyList<RelationalOrder> orders = scenario switch
        {
            0 => null!,
            1 => [null!],
            duplicate => [new("id", false), new("id", true)],
            blank => [new(" ", false)],
            _ => [new("bad\0name", false)],
        };
        object?[] bound = scenario == duplicate ? [1, 1] : [1];
        var options = new RelationalScan { OrderBy = orders, After = before ? null : bound, Before = before ? bound : null };
        var opened = false;
        var database = new RelationalDatabase(() =>
        {
            opened = true;
            return new RecordingConnection();
        });
        Func<object>[] scans =
        [
            () => SqliteLive.ScanAsync(database, "t", "main", options, CancellationToken.None),
            () => PostgreSqlLive.ScanAsync(database, "t", "public", options, CancellationToken.None),
            () => MySqlLive.ScanAsync(database, "t", null, options, CancellationToken.None),
            () => SqlServerLive.ScanAsync(database, "t", "dbo", options, CancellationToken.None),
        ];
        foreach (var scan in scans)
        {
            if (scenario <= 1)
            {
                await Assert.That(scan).Throws<ArgumentNullException>();
            }
            else
            {
                await Assert.That(scan).Throws<ArgumentException>();
            }

            await Assert.That(opened).IsFalse();
        }
    }
}
