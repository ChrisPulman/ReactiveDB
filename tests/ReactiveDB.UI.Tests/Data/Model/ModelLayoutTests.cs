// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.UI.Data.Model;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Checks the arrangement of tables.</summary>
public sealed class ModelLayoutTests
{
    /// <summary>Tables of a large database.</summary>
    private const int ManyTables = 1000;

    /// <summary>Width of a table.</summary>
    private const double Width = 180;

    /// <summary>Height of a line in a table.</summary>
    private const double Line = 20;

    /// <summary>Tables with different heights.</summary>
    private const int Heights = 17;

    /// <summary>Mixes the bits of a number.</summary>
    private const int Mixing = 0x_1E37_79B9;

    /// <summary>Tables that nothing refers to.</summary>
    private const int Alone = 40;

    /// <summary>Longest arrangement on a slow build machine without optimized code.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(8);

    /// <summary>A thousand tables are arranged without overlaps, and always in the same way.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task ManyTablesDoNotOverlap()
    {
        var (sizes, links) = Create(ManyTables);
        var started = Stopwatch.GetTimestamp();
        var places = ModelLayout.Arrange(sizes, links, CancellationToken.None);
        var elapsed = Stopwatch.GetElapsedTime(started);
        await TestContext.Current!.OutputWriter.WriteLineAsync($"Arranged {ManyTables} tables and {links.Count} relations in {elapsed.TotalMilliseconds:F0} ms");
        await Assert.That(CountOverlaps(sizes, places)).IsEqualTo(0);
        await Assert.That(places.SequenceEqual(ModelLayout.Arrange(sizes, links, CancellationToken.None))).IsTrue();
        await Assert.That(elapsed).IsLessThan(Limit);
    }

    /// <summary>A referenced table is left of the tables that refer to it, also when tables refer to each other in a circle.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReferencedTablesComeFirst()
    {
        (double Width, double Height)[] sizes = [(Width, Line), (Width, Line), (Width, Line), (Width, Line)];
        const int Second = 1;
        const int Third = 2;
        const int Fourth = 3;
        var places = ModelLayout.Arrange(sizes, [(Second, 0), (Third, Second), (Fourth, Second), (0, 0)], CancellationToken.None);
        await Assert.That(places[0].X).IsLessThan(places[Second].X);
        await Assert.That(places[Second].X).IsLessThan(places[Third].X);
        await Assert.That(places[Third].X).IsEqualTo(places[Fourth].X);
        var circle = ModelLayout.Arrange(sizes, [(0, Second), (Second, Third), (Third, 0)], CancellationToken.None);
        await Assert.That(CountOverlaps(sizes, circle)).IsEqualTo(0);
    }

    /// <summary>The arrangement stops when it is no longer needed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArrangementCanBeCanceled()
    {
        var (sizes, links) = Create(ManyTables);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(() => ModelLayout.Arrange(sizes, links, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Creates tables of which most refer to one or two earlier ones.</summary>
    /// <param name="count">Number of tables.</param>
    /// <returns>Sizes and references.</returns>
    private static ((double Width, double Height)[] Sizes, List<(int From, int To)> Links) Create(int count)
    {
        var sizes = new (double Width, double Height)[count];
        var links = new List<(int From, int To)>();
        for (var index = 0; index < count; index++)
        {
            sizes[index] = (Width + Vary(index, Heights), Line * (1 + Vary(index, Heights)));
            if (index <= Alone)
            {
                continue;
            }

            links.Add((index, Vary(index, index)));
            links.Add((index, Vary(index, Alone)));
        }

        return (sizes, links);
    }

    /// <summary>Calculates a number that looks random and is always the same.</summary>
    /// <param name="index">Position.</param>
    /// <param name="limit">Limit of the number.</param>
    /// <returns>The number.</returns>
    private static int Vary(int index, int limit) => (int)((uint)(index * Mixing) % (uint)limit);

    /// <summary>Counts pairs of tables that cover each other.</summary>
    /// <param name="sizes">Sizes.</param>
    /// <param name="places">Places.</param>
    /// <returns>Number of pairs.</returns>
    private static int CountOverlaps((double Width, double Height)[] sizes, (double X, double Y)[] places)
    {
        var count = 0;
        for (var first = 0; first < sizes.Length; first++)
        {
            for (var second = first + 1; second < sizes.Length; second++)
            {
                count += Overlap(places[first].X, sizes[first].Width, places[second].X, sizes[second].Width)
                    && Overlap(places[first].Y, sizes[first].Height, places[second].Y, sizes[second].Height) ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>Reports whether two ranges share a part.</summary>
    /// <param name="first">Start of the first range.</param>
    /// <param name="firstLength">Length of the first range.</param>
    /// <param name="second">Start of the second range.</param>
    /// <param name="secondLength">Length of the second range.</param>
    /// <returns>Whether they do.</returns>
    private static bool Overlap(double first, double firstLength, double second, double secondLength) => first < second + secondLength && second < first + firstLength;
}
