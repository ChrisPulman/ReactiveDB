// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Divides a continuous axis into ranges with round limits.</summary>
/// <param name="Start">Lower limit of the first range.</param>
/// <param name="Width">Width of each range.</param>
/// <param name="Count">Number of ranges.</param>
internal sealed record ChartBins(double Start, double Width, int Count)
{
    /// <summary>Tolerance for a value on the upper limit of the last range.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Round lengths of time in seconds, from one second to one year.</summary>
    private static readonly double[] Lengths = [1, 5, 15, 60, 300, 900, 3600, 10_800, 21_600, 43_200, 86_400, 172_800, 604_800, 1_209_600, 2_592_000, 7_776_000, 31_536_000];

    /// <summary>Chooses the ranges.</summary>
    /// <param name="column">Column with numbers or times.</param>
    /// <param name="domain">Covered part.</param>
    /// <param name="count">Largest number of ranges.</param>
    /// <param name="isWhole">Whether every number is whole.</param>
    /// <returns>The ranges.</returns>
    internal static ChartBins Create(ChartColumn column, ChartRange domain, int count, bool isWhole)
    {
        var width = ChartTicks.Distance(domain.Length, count);
        width = isWhole ? Math.Max(1, Math.Ceiling(width)) : width;
        if (column.Kind is AxisKind.Time && domain.Length > count)
        {
            var length = Array.Find(Lengths, value => domain.Length / value <= count);
            width = length > 0 ? length : width;
        }

        if (domain.Length == 0 && !isWhole)
        {
            width = domain.From == 0 ? 1 : Math.Abs(domain.From) / count;
        }

        var start = Math.Floor((domain.From / width) + Tolerance) * width;
        return new(start, width, Math.Max(1, (int)Math.Floor(((domain.To - start) / width) + Tolerance) + 1));
    }

    /// <summary>Finds the range of a value.</summary>
    /// <param name="value">Number.</param>
    /// <returns>The position, or -1 for a value outside every range.</returns>
    internal int Find(double value)
    {
        var index = Math.Floor(((value - Start) / Width) + Tolerance);
        return index >= 0 && index < Count ? (int)index : -1;
    }

    /// <summary>Returns the lower limit of a range.</summary>
    /// <param name="index">Position.</param>
    /// <returns>The limit.</returns>
    internal double From(int index) => Start + (index * Width);

    /// <summary>Creates an axis that covers every range.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The axis.</returns>
    internal ChartAxis Axis(ChartColumn column) => new(column.Kind, column.Name, Start, From(Count)) { Step = Width, IsWhole = double.IsInteger(Start) && double.IsInteger(Width) };
}
