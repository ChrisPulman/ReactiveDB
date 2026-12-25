// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>Arranges the tables of a diagram. Related tables form groups, and the groups are packed beside each other. The same input always gives the same result.</summary>
internal sealed class ModelLayout
{
    /// <summary>Space between boxes above each other.</summary>
    internal const double RowGap = 28;

    /// <summary>Space between groups and between tables without relations.</summary>
    private const double GroupGap = 56;

    /// <summary>Preferred width of the diagram relative to its height.</summary>
    private const double Aspect = 1.6;

    /// <summary>Box sizes.</summary>
    private readonly (double Width, double Height)[] _sizes;

    /// <summary>Referenced tables of every table.</summary>
    private readonly SortedSet<int>[] _parents;

    /// <summary>Referring tables of every table.</summary>
    private readonly SortedSet<int>[] _children;

    /// <summary>Top left corners.</summary>
    private readonly (double X, double Y)[] _positions;

    /// <summary>Initializes a new instance of the <see cref="ModelLayout"/> class.</summary>
    /// <param name="sizes">Box sizes.</param>
    /// <param name="links">References between boxes.</param>
    private ModelLayout((double Width, double Height)[] sizes, IReadOnlyList<(int From, int To)> links)
    {
        _sizes = sizes;
        _positions = new (double X, double Y)[sizes.Length];
        _parents = new SortedSet<int>[sizes.Length];
        _children = new SortedSet<int>[sizes.Length];
        for (var index = 0; index < sizes.Length; index++)
        {
            _parents[index] = [];
            _children[index] = [];
        }

        foreach (var (from, to) in links)
        {
            if (from == to)
            {
                continue;
            }

            _ = _parents[from].Add(to);
            _ = _children[to].Add(from);
        }
    }

    /// <summary>Arranges boxes from referenced tables on the left to referring tables on the right.</summary>
    /// <param name="sizes">Box sizes.</param>
    /// <param name="links">References as positions of the referring and the referenced box.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Top left corners in the order of the boxes.</returns>
    internal static (double X, double Y)[] Arrange((double Width, double Height)[] sizes, IReadOnlyList<(int From, int To)> links, CancellationToken cancellationToken)
    {
        var layout = new ModelLayout(sizes, links);
        layout.Arrange(cancellationToken);
        return layout._positions;
    }

    /// <summary>Arranges every group and packs them.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    private void Arrange(CancellationToken cancellationToken)
    {
        var groups = new List<(int[] Members, double Width, double Height)>();
        var single = new List<int>();
        var seen = new bool[_sizes.Length];
        for (var index = 0; index < _sizes.Length; index++)
        {
            if (seen[index])
            {
                continue;
            }

            var members = Collect(index, seen);
            if (members.Length == 1)
            {
                single.Add(index);
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var (width, height) = new LayeredGroup(members, _sizes, _parents, _children, _positions).Arrange();
            groups.Add((members, width, height));
        }

        // The largest group comes first, and tables without relations fill the end.
        groups.Sort(static (left, right) => right.Members.Length.CompareTo(left.Members.Length) is var order && order != 0 ? order : left.Members[0].CompareTo(right.Members[0]));
        foreach (var index in single)
        {
            groups.Add(([index], _sizes[index].Width, _sizes[index].Height));
        }

        Pack(groups);
    }

    /// <summary>Finds every box that is connected with one.</summary>
    /// <param name="start">First box.</param>
    /// <param name="seen">Boxes that already belong to a group.</param>
    /// <returns>The group in ascending order.</returns>
    private int[] Collect(int start, bool[] seen)
    {
        var members = new List<int> { start };
        seen[start] = true;
        for (var index = 0; index < members.Count; index++)
        {
            Add(_parents[members[index]]);
            Add(_children[members[index]]);
        }

        members.Sort();
        return [.. members];

        void Add(SortedSet<int> related)
        {
            foreach (var box in related)
            {
                if (seen[box])
                {
                    continue;
                }

                seen[box] = true;
                members.Add(box);
            }
        }
    }

    /// <summary>Places groups in lines from left to right.</summary>
    /// <param name="groups">Groups with their sizes. Their boxes are relative to the group.</param>
    private void Pack(List<(int[] Members, double Width, double Height)> groups)
    {
        var area = 0.0;
        var widest = 0.0;
        foreach (var (_, width, height) in groups)
        {
            area += (width + GroupGap) * (height + GroupGap);
            widest = Math.Max(widest, width);
        }

        var limit = Math.Max(widest, Math.Sqrt(area * Aspect));
        var (left, top, line) = (0.0, 0.0, 0.0);
        foreach (var (members, width, height) in groups)
        {
            if (left > 0 && left + width > limit)
            {
                top += line + GroupGap;
                (left, line) = (0, 0);
            }

            foreach (var box in members)
            {
                _positions[box] = (Math.Round(_positions[box].X + left), Math.Round(_positions[box].Y + top));
            }

            left += width + GroupGap;
            line = Math.Max(line, height);
        }
    }
}
