// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation.Peers;
using Avalonia.Input;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks how dates and times are shown in one column.</summary>
public sealed class GridMomentTests
{
    /// <summary>The first moment of a day.</summary>
    private static readonly DateTime _midnight = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Midnight is written out in a column with times, also in rows above the first time. A column with days only shows days.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MidnightIsATimeAmongTimes()
    {
        using var rows = new RowList("day", "time");
        rows.Replace([[_midnight, _midnight], [_midnight.AddDays(1), _midnight.AddSeconds(1)]]);
        await GridWindow.RunAsync(rows, static async window =>
        {
            var peer = (ResultGridPeer)ControlAutomationPeer.CreatePeerForElement(window.Grid);
            await Assert.That(peer.Value).IsEqualTo("day: 2026-01-01, row 1");
            window.Press(PhysicalKey.ArrowRight);
            await Assert.That(peer.Value).IsEqualTo("time: 2026-01-01 00:00:00, row 1");
            window.Press(PhysicalKey.ArrowDown);
            await Assert.That(peer.Value).IsEqualTo("time: 2026-01-01 00:00:01, row 2");
        });
    }

    /// <summary>Another result in the same grid starts without knowledge of the previous one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnsAreForgotten()
    {
        var moments = new GridMoments();
        await Assert.That(moments.Learn(0, _midnight)).IsFalse();
        await Assert.That(moments.Learn(0, "text")).IsFalse();
        await Assert.That(moments.Learn(0, _midnight.AddTicks(1))).IsTrue();
        await Assert.That(moments.Learn(0, _midnight.AddTicks(1))).IsFalse();
        await Assert.That(moments.Preview(0, _midnight)).IsEqualTo("2026-01-01 00:00:00");
        await Assert.That(moments.Preview(1, _midnight)).IsEqualTo("2026-01-01");
        moments.Clear();
        await Assert.That(moments.Preview(0, _midnight)).IsEqualTo("2026-01-01");
    }
}
