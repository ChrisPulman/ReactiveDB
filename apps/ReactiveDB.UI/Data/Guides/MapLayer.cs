// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Shapes of a result, limited so that a large result needs little memory and stays fast.</summary>
/// <param name="Shapes">Shapes in the order of their rows.</param>
/// <param name="Bounds">Rectangle around all of them.</param>
/// <param name="Rows">Number of rows of the result.</param>
/// <param name="Read">Number of rows that were read.</param>
internal sealed record MapLayer(IReadOnlyList<MapShape> Shapes, MapBounds Bounds, int Rows, int Read)
{
    /// <summary>Largest number of shapes.</summary>
    internal const int MaximumShapes = 50_000;

    /// <summary>Largest number of points, which need 16 bytes each.</summary>
    internal const int MaximumPoints = 2_000_000;

    /// <summary>Groups of rows that are read when a data source has the rows, because every group is a request.</summary>
    private const int Groups = 50;

    /// <summary>Groups of rows that are read when this application has the rows. Results are stored in pages, so that single rows would be slow.</summary>
    private const int LocalGroups = 1_000;

    /// <summary>Gets an empty layer.</summary>
    internal static MapLayer Empty { get; } = new([], MapBounds.Empty, 0, 0);

    /// <summary>Gets a value indicating whether some rows were left out.</summary>
    internal bool IsSample => Read < Rows;

    /// <summary>Gets the factor that makes a degree east as long as a degree north in the middle of the map.</summary>
    internal double Stretch
    {
        get
        {
            const double smallest = 0.1;
            return Bounds.IsEarth ? Math.Max(smallest, Math.Cos(double.DegreesToRadians(Bounds.Middle.Y))) : 1;
        }
    }

    /// <summary>Reads the shapes of a result. Large results are represented by rows from every part of them.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="columns">Columns with the shapes.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The shapes.</returns>
    internal static async Task<MapLayer> ReadAsync(IRowSource rows, MapColumns columns, CancellationToken cancellationToken)
    {
        var shapes = new List<MapShape>();
        var builder = new ShapeBuilder();
        var bounds = MapBounds.Empty;
        var count = rows.Count;
        var (points, read) = (0L, 0);
        await foreach (var (index, values) in SampleAsync(rows, count, cancellationToken).ConfigureAwait(false))
        {
            if (points >= MaximumPoints)
            {
                break;
            }

            read++;
            if (!columns.TryRead(values, builder) || builder.Build(index) is not { } shape)
            {
                continue;
            }

            shapes.Add(shape);
            points += shape.Points.Length;
            bounds = bounds.With(shape.Bounds);
        }

        return new(shapes, bounds, count, read);
    }

    /// <summary>Reads rows from every part of a result.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows with their index.</returns>
    private static async IAsyncEnumerable<(int Index, object?[] Values)> SampleAsync(
        IRowSource rows,
        int count,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var isComplete = count <= MaximumShapes;
        var length = MaximumShapes / (rows.IsLocal ? LocalGroups : Groups);
        var groups = MaximumShapes / length;
        if (isComplete)
        {
            (length, groups) = (count, Math.Min(count, 1));
        }

        for (var group = 0; group < groups; group++)
        {
            var index = groups == 1 ? 0 : (int)((long)group * (count - length) / (groups - 1));
            await foreach (var values in rows.ScanAsync(index, Math.Min(count, index + length), cancellationToken).ConfigureAwait(false))
            {
                yield return (index, values);
                index++;
            }
        }
    }
}
