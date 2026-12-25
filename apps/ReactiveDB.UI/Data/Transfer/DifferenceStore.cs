// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Differences of a comparison, kept in memory or in a temporary file while they are found and shown.</summary>
internal sealed class DifferenceStore : IDisposable
{
    /// <summary>First size of the list of kinds.</summary>
    private const int InitialKinds = 256;

    /// <summary>Columns that count, by their position in the comparison.</summary>
    private readonly bool[] _counted;

    /// <summary>Kind, left row and right row of every difference.</summary>
    private readonly ResultPages _rows = new(new());

    /// <summary>Number of columns of the left table.</summary>
    private readonly int _width;

    /// <summary>Kind of every difference, replaced when it is full.</summary>
    private DifferenceKind[] _kinds = new DifferenceKind[InitialKinds];

    /// <summary>Initializes a new instance of the <see cref="DifferenceStore"/> class.</summary>
    /// <param name="plan">What is compared.</param>
    internal DifferenceStore(ComparePlan plan)
    {
        Plan = plan;
        Comparer = new(plan.Left.Side, plan.Right.Side, plan.Key);
        _width = plan.Left.Side.Table.Columns.Count;
        var chosen = new HashSet<string>(plan.Columns, StringComparer.OrdinalIgnoreCase);
        _counted = Array.ConvertAll(Comparer.Columns, column => chosen.Contains(column.Name));
    }

    /// <summary>Gets the compared sides.</summary>
    internal ComparePlan Plan { get; }

    /// <summary>Gets the comparison.</summary>
    internal RowComparer Comparer { get; }

    /// <summary>Gets the number of differences found so far.</summary>
    internal int Count => _rows.Count;

    /// <summary>Gets the stored rows, whose signal tells when a page was loaded.</summary>
    internal IRowSource Rows => _rows;

    /// <summary>Gets the number of rows and differences.</summary>
    internal CompareCounts Counts { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Comparer.Dispose();
        _rows.Dispose();
    }

    /// <summary>Reads both sides and keeps every difference.</summary>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the comparison. The differences found until then stay.</param>
    /// <returns>Completion of the comparison.</returns>
    /// <exception cref="IOException">The differences do not fit on the disk.</exception>
    internal async Task FillAsync(IProgress<CompareCounts> progress, CancellationToken cancellationToken)
    {
        var counts = default(CompareCounts);
        using var reading = Comparer.Counts.Subscribe(read =>
        {
            Counts = counts with { Left = read.Left, Right = read.Right };
            progress.Report(Counts);
        });
        await foreach (var difference in Comparer.CompareAsync(cancellationToken).ConfigureAwait(false))
        {
            var columns = difference.Columns.Count == 0 ? difference.Columns : FindCounted(difference.Columns);
            if (difference.Kind is DifferenceKind.Changed && columns.Count == 0)
            {
                continue;
            }

            counts = counts.Add(difference.Kind);
            Add(difference);
        }

        Counts = counts with { Left = Comparer.Counts.Value.Left, Right = Comparer.Counts.Value.Right };
        _rows.Complete();
        progress.Report(Counts);
    }

    /// <summary>Gets the kind of a difference.</summary>
    /// <param name="index">Position.</param>
    /// <returns>Kind.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal DifferenceKind Kind(int index) => Volatile.Read(ref _kinds)[index];

    /// <summary>Restores a difference from its stored form.</summary>
    /// <param name="index">Position.</param>
    /// <param name="row">Stored row.</param>
    /// <returns>Difference with the columns that count.</returns>
    internal RowDifference Restore(int index, object?[] row)
    {
        var kind = Kind(index);
        var left = kind is DifferenceKind.Added ? null : row[.._width];
        var right = kind is DifferenceKind.Removed ? null : row[_width..];
        return new(kind, left, right, left is null || right is null ? [] : FindChanged(left, right));
    }

    /// <summary>Selects the columns that count.</summary>
    /// <param name="columns">Changed columns.</param>
    /// <returns>Positions in the comparison.</returns>
    private List<int> FindCounted(IReadOnlyList<int> columns)
    {
        var counted = new List<int>(columns.Count);
        foreach (var column in columns)
        {
            if (_counted[column])
            {
                counted.Add(column);
            }
        }

        return counted;
    }

    /// <summary>Finds the changed columns that count.</summary>
    /// <param name="left">Row of the left table.</param>
    /// <param name="right">Row of the right table.</param>
    /// <returns>Positions in the comparison.</returns>
    private List<int> FindChanged(object?[] left, object?[] right)
    {
        var changed = new List<int>();
        for (var index = 0; index < _counted.Length; index++)
        {
            if (_counted[index] && !Comparer.Columns[index].AreEqual(left, right))
            {
                changed.Add(index);
            }
        }

        return changed;
    }

    /// <summary>Keeps a difference.</summary>
    /// <param name="difference">Difference.</param>
    /// <exception cref="IOException">The disk is full.</exception>
    private void Add(RowDifference difference)
    {
        var row = new object?[_width + Plan.Right.Side.Table.Columns.Count];
        difference.Left?.CopyTo(row, 0);
        difference.Right?.CopyTo(row, _width);
        var count = _rows.Count;
        if (count == _kinds.Length)
        {
            var kinds = new DifferenceKind[count << 1];
            _kinds.CopyTo(kinds, 0);
            Volatile.Write(ref _kinds, kinds);
        }

        // The kind is stored before the row is counted, so a reader never finds a row without its kind.
        _kinds[count] = difference.Kind;
        if (!_rows.Add(row))
        {
            throw new IOException(_rows.Problem);
        }
    }
}
