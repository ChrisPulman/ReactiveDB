// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Measures frames and the first display of large results.</summary>
/// <remarks>The time limits leave room for slow build machines without optimized code. The output has the measured times.</remarks>
[NotInParallel]
public sealed class GridPerformanceTests
{
    /// <summary>Rows in a large result.</summary>
    private const int ManyRows = 1_000_000;

    /// <summary>Columns in a large result.</summary>
    private const int FewColumns = 10;

    /// <summary>Columns in a very wide result.</summary>
    private const int ManyColumns = 5000;

    /// <summary>Frames in one measurement.</summary>
    private const int Frames = 50;

    /// <summary>Position of the median frame.</summary>
    private const int MiddleFrame = Frames / 2;

    /// <summary>Distance scrolled before each frame, which shows only new rows.</summary>
    private const double Step = 12_000;

    /// <summary>Longest typical frame.</summary>
    private static readonly TimeSpan FrameLimit = TimeSpan.FromMilliseconds(150);

    /// <summary>Longest first display of a very wide result.</summary>
    private static readonly TimeSpan ShowLimit = TimeSpan.FromSeconds(1);

    /// <summary>A frame costs the same for a million rows as for a few, and reads only the visible ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScrollsMillionRows()
    {
        using var rows = Create(ManyRows, FewColumns);
        await GridWindow.RunAsync(rows, async window =>
        {
            var times = new List<TimeSpan>(Frames);
            rows.Requests.Clear();
            for (var frame = 0; frame < Frames; frame++)
            {
                var started = Stopwatch.GetTimestamp();
                window.Grid.Offset += new Vector(0, Step);
                GridWindow.Draw();
                times.Add(Stopwatch.GetElapsedTime(started));
            }

            times.Sort();
            var visible = (window.Grid.Viewport.Height / window.Grid.RowHeight) + 1 + 1;
            await TestContext.Current!.OutputWriter.WriteLineAsync($"Frame of 1M rows: {times[MiddleFrame].TotalMilliseconds:F2} ms, slowest {times[^1].TotalMilliseconds:F2} ms");
            await Assert.That((double)rows.Requests.Count).IsLessThanOrEqualTo(visible * Frames);
            await Assert.That(times[MiddleFrame]).IsLessThan(FrameLimit);
        });
    }

    /// <summary>A very wide result opens without measuring the columns that are not visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpensManyColumns()
    {
        using var rows = Create(FewColumns, ManyColumns);
        using var warm = Create(1, 1);
        await GridWindow.RunAsync(warm, async window =>
        {
            var started = Stopwatch.GetTimestamp();
            window.Grid.Show(rows);
            GridWindow.Draw();
            var elapsed = Stopwatch.GetElapsedTime(started);
            await TestContext.Current!.OutputWriter.WriteLineAsync($"First display of 5,000 columns: {elapsed.TotalMilliseconds:F1} ms");
            await Assert.That(window.Grid.Columns.Count).IsEqualTo(ManyColumns);
            await Assert.That(window.Grid.Columns.State(0).Measured).IsGreaterThan(0);
            await Assert.That(window.Grid.Columns.State(ManyColumns - 1).Measured).IsEqualTo(0);
            await Assert.That(elapsed).IsLessThan(ShowLimit);
        });
    }

    /// <summary>Creates rows that are calculated when they are read.</summary>
    /// <param name="count">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <returns>The rows.</returns>
    private static PendingRows Create(int count, int columns)
    {
        var names = new string[columns];
        for (var column = 0; column < columns; column++)
        {
            names[column] = $"column_{column}";
        }

        var rows = new PendingRows(count, names);
        rows.Load();
        return rows;
    }
}
