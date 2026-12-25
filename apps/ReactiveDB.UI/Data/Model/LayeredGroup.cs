// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>Arranges connected boxes in columns, so that most lines run from one column to the next without crossing.</summary>
/// <param name="members">Boxes of the group.</param>
/// <param name="sizes">Sizes of all boxes.</param>
/// <param name="parents">Referenced boxes of every box.</param>
/// <param name="children">Referring boxes of every box.</param>
/// <param name="positions">Receives the top left corners, relative to the group.</param>
internal sealed class LayeredGroup(
    int[] members,
    (double Width, double Height)[] sizes,
    SortedSet<int>[] parents,
    SortedSet<int>[] children,
    (double X, double Y)[] positions)
{
    /// <summary>Space between columns, in which the lines turn.</summary>
    private const double ColumnGap = 88;

    /// <summary>Sweeps that reduce crossing lines.</summary>
    private const int OrderRounds = 12;

    /// <summary>Sweeps that move boxes towards their neighbors.</summary>
    private const int AlignRounds = 8;

    /// <summary>Height up to which a column is never divided.</summary>
    private const double MinimumHeight = 1400;

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Column of each box before tall columns are divided.</summary>
    private readonly Dictionary<int, int> _layers = [];

    /// <summary>Relative position of each box in its column, from zero to one.</summary>
    private readonly Dictionary<int, double> _places = [];

    /// <summary>Boxes of each column from top to bottom.</summary>
    private readonly List<List<int>> _columns = [];

    /// <summary>Arranges the boxes.</summary>
    /// <returns>Size of the group.</returns>
    internal (double Width, double Height) Arrange()
    {
        Rank();
        Tighten();
        Fill();
        for (var round = 0; round < OrderRounds; round++)
        {
            Order((round & 1) == 0);
        }

        Divide();
        return Place();
    }

    /// <summary>Selects the box of a circle with the fewest missing references.</summary>
    /// <param name="waiting">Boxes without a column.</param>
    /// <param name="missing">References without a column by box.</param>
    /// <returns>The box.</returns>
    private static int Easiest(SortedSet<int> waiting, Dictionary<int, int> missing)
    {
        var best = waiting.Min;
        foreach (var box in waiting)
        {
            best = missing[box] < missing[best] ? box : best;
        }

        return best;
    }

    /// <summary>Calculates the average position of some boxes.</summary>
    /// <param name="boxes">Boxes.</param>
    /// <param name="places">Positions by box.</param>
    /// <returns>The average, or null without boxes.</returns>
    private static double? Average(SortedSet<int> boxes, Dictionary<int, double> places)
    {
        var sum = 0.0;
        foreach (var box in boxes)
        {
            sum += places[box];
        }

        return boxes.Count == 0 ? null : sum / boxes.Count;
    }

    /// <summary>Finds the vertical positions closest to the wanted ones that keep the order and the distances.</summary>
    /// <param name="column">Boxes from top to bottom.</param>
    /// <param name="wanted">Wanted top of each box.</param>
    /// <param name="sizes">Sizes of all boxes.</param>
    /// <param name="tops">Receives the top of each box.</param>
    private static void Fit(List<int> column, double[] wanted, (double Width, double Height)[] sizes, double[] tops)
    {
        // Boxes that would overlap are joined to a block, which moves to the average of what its boxes want.
        var blocks = new List<(int Start, double Sum, int Count)>();
        var offsets = new double[column.Count];
        for (var index = 0; index < column.Count; index++)
        {
            offsets[index] = index == 0 ? 0 : offsets[index - 1] + sizes[column[index - 1]].Height + ModelLayout.RowGap;
            var block = (Start: index, Sum: wanted[index] - offsets[index], Count: 1);
            while (blocks is [.., var last] && last.Sum / last.Count > block.Sum / block.Count)
            {
                block = (last.Start, last.Sum + block.Sum, last.Count + block.Count);
                blocks.RemoveAt(blocks.Count - 1);
            }

            blocks.Add(block);
        }

        foreach (var (start, sum, count) in blocks)
        {
            for (var index = start; index < start + count; index++)
            {
                tops[index] = (sum / count) + offsets[index];
            }
        }
    }

    /// <summary>Puts every box to the right of the boxes that it refers to. In a circle of references, one of them points back.</summary>
    private void Rank()
    {
        var waiting = new SortedSet<int>(members);
        var missing = new Dictionary<int, int>(members.Length);
        var ready = new Queue<int>();
        foreach (var box in members)
        {
            missing[box] = parents[box].Count;
            if (missing[box] == 0)
            {
                ready.Enqueue(box);
            }
        }

        while (waiting.Count != 0)
        {
            if (!ready.TryDequeue(out var next))
            {
                next = Easiest(waiting, missing);
            }

            if (!waiting.Remove(next))
            {
                continue;
            }

            _layers[next] = Last(parents[next]) + 1;
            foreach (var child in children[next])
            {
                missing[child]--;
                if (missing[child] == 0)
                {
                    ready.Enqueue(child);
                }
            }
        }
    }

    /// <summary>Finds the last column of some boxes.</summary>
    /// <param name="boxes">Boxes, of which some can have no column yet.</param>
    /// <returns>The column, or -1.</returns>
    private int Last(SortedSet<int> boxes)
    {
        var last = -1;
        foreach (var box in boxes)
        {
            last = Math.Max(last, _layers.GetValueOrDefault(box, -1));
        }

        return last;
    }

    /// <summary>Moves referenced boxes next to the first box that refers to them, which shortens lines.</summary>
    private void Tighten()
    {
        int[] order = [.. members];
        Array.Sort(order, (left, right) => _layers[right].CompareTo(_layers[left]) is var result && result != 0 ? result : left.CompareTo(right));
        foreach (var box in order)
        {
            var next = int.MaxValue;
            foreach (var child in children[box])
            {
                next = _layers[child] > _layers[box] ? Math.Min(next, _layers[child]) : next;
            }

            if (next != int.MaxValue)
            {
                _layers[box] = next - 1;
            }
        }
    }

    /// <summary>Creates the columns that are used.</summary>
    private void Fill()
    {
        var used = new SortedDictionary<int, List<int>>();
        foreach (var box in members)
        {
            var layer = _layers[box];
            if (!used.TryGetValue(layer, out var column))
            {
                used.Add(layer, column = []);
            }

            column.Add(box);
        }

        foreach (var column in used.Values)
        {
            _columns.Add(column);
            Number(column);
        }
    }

    /// <summary>Stores the relative position of each box in a column.</summary>
    /// <param name="column">Boxes from top to bottom.</param>
    private void Number(List<int> column)
    {
        for (var index = 0; index < column.Count; index++)
        {
            _places[column[index]] = (index + Half) / column.Count;
        }
    }

    /// <summary>Sorts the boxes of each column by the average position of their neighbors.</summary>
    /// <param name="forward">Whether to follow the referenced boxes from left to right, or the referring ones from right to left.</param>
    private void Order(bool forward)
    {
        for (var step = 0; step < _columns.Count; step++)
        {
            var column = _columns[forward ? step : _columns.Count - 1 - step];
            var wanted = new Dictionary<int, double>(column.Count);
            foreach (var box in column)
            {
                wanted[box] = Average(forward ? parents[box] : children[box], _places) ?? _places[box];
            }

            column.Sort((left, right) => wanted[left].CompareTo(wanted[right]) is var order && order != 0 ? order : _places[left].CompareTo(_places[right]));
            Number(column);
        }
    }

    /// <summary>Divides columns that would make the diagram much taller than wide, such as the many tables around a central one.</summary>
    private void Divide()
    {
        var area = 0.0;
        foreach (var box in members)
        {
            area += (sizes[box].Width + ColumnGap) * (sizes[box].Height + ModelLayout.RowGap);
        }

        var limit = Math.Max(MinimumHeight, Math.Sqrt(area));
        for (var index = 0; index < _columns.Count; index++)
        {
            var column = _columns[index];
            var parts = (int)Math.Ceiling(Height(column) / limit);
            if (parts == 1)
            {
                continue;
            }

            var length = (int)Math.Ceiling((double)column.Count / parts);
            _columns.RemoveAt(index);
            for (var start = 0; start < column.Count; start += length, index++)
            {
                _columns.Insert(index, column.GetRange(start, Math.Min(length, column.Count - start)));
            }

            index--;
        }
    }

    /// <summary>Calculates the height of a column.</summary>
    /// <param name="column">Boxes.</param>
    /// <returns>The height with the space between the boxes.</returns>
    private double Height(List<int> column)
    {
        var height = 0.0;
        foreach (var box in column)
        {
            height += sizes[box].Height + ModelLayout.RowGap;
        }

        return height;
    }

    /// <summary>Calculates the coordinates.</summary>
    /// <returns>Size of the group.</returns>
    private (double Width, double Height) Place()
    {
        var centers = new Dictionary<int, double>(members.Length);
        foreach (var column in _columns)
        {
            var top = -Height(column) * Half;
            foreach (var box in column)
            {
                centers[box] = top + (sizes[box].Height * Half);
                top += sizes[box].Height + ModelLayout.RowGap;
            }
        }

        for (var round = 0; round < AlignRounds; round++)
        {
            Align(centers, (round & 1) == 0);
        }

        return Store(centers);
    }

    /// <summary>Moves the boxes of each column towards their neighbors.</summary>
    /// <param name="centers">Vertical centers by box.</param>
    /// <param name="forward">Whether to follow the referenced boxes from left to right, or the referring ones from right to left.</param>
    private void Align(Dictionary<int, double> centers, bool forward)
    {
        for (var step = 0; step < _columns.Count; step++)
        {
            var column = _columns[forward ? step : _columns.Count - 1 - step];
            var wanted = new double[column.Count];
            var tops = new double[column.Count];
            for (var index = 0; index < column.Count; index++)
            {
                var box = column[index];
                var center = Average(forward ? parents[box] : children[box], centers) ?? centers[box];
                wanted[index] = center - (sizes[box].Height * Half);
            }

            Fit(column, wanted, sizes, tops);
            for (var index = 0; index < column.Count; index++)
            {
                centers[column[index]] = tops[index] + (sizes[column[index]].Height * Half);
            }
        }
    }

    /// <summary>Writes the corners of the boxes.</summary>
    /// <param name="centers">Vertical centers by box.</param>
    /// <returns>Size of the group.</returns>
    private (double Width, double Height) Store(Dictionary<int, double> centers)
    {
        var (first, last, left) = (double.MaxValue, double.MinValue, 0.0);
        foreach (var box in members)
        {
            first = Math.Min(first, centers[box] - (sizes[box].Height * Half));
            last = Math.Max(last, centers[box] + (sizes[box].Height * Half));
        }

        foreach (var column in _columns)
        {
            var width = 0.0;
            foreach (var box in column)
            {
                positions[box] = (left, centers[box] - (sizes[box].Height * Half) - first);
                width = Math.Max(width, sizes[box].Width);
            }

            left += width + ColumnGap;
        }

        return (left - ColumnGap, last - first);
    }
}
