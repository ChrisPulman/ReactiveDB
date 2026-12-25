// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Places tiles in reading order on a board with equal cells.</summary>
internal sealed class TilePanel : Panel
{
    /// <summary>Height of a cell.</summary>
    internal const double CellHeight = 138;

    /// <summary>Space between two cells.</summary>
    internal const double Space = 10;

    /// <summary>Smallest width of a cell.</summary>
    private const double CellWidth = 225;

    /// <summary>Cells of each tile.</summary>
    private readonly List<PixelRect> _places = [];

    /// <summary>Gets the present number of columns.</summary>
    internal int Columns { get; private set; } = 1;

    /// <summary>Finds the tile at a place.</summary>
    /// <param name="place">Place on the board.</param>
    /// <returns>The position in the reading order. Places outside belong to the last tile.</returns>
    internal int IndexAt(Point place)
    {
        for (var index = 0; index < Children.Count; index++)
        {
            if (Children[index].Bounds.Inflate(Space).Contains(place))
            {
                return index;
            }
        }

        return Children.Count - 1;
    }

    /// <summary>Finds the size of a tile whose corner moved. A larger tile can move to the next row, so its present place does not count.</summary>
    /// <param name="tile">Settings before the drag.</param>
    /// <param name="moved">Distance since the start of the drag.</param>
    /// <returns>Numbers of columns and rows.</returns>
    internal (int Width, int Height) SizeAfter(DashboardTile tile, Vector moved)
    {
        var cell = CellSize(Bounds.Width) + Space;
        return (
            Math.Clamp(Math.Min(tile.Width, Columns) + (int)Math.Round(moved.X / cell), 1, Columns),
            Math.Clamp(tile.Height + (int)Math.Round(moved.Y / (CellHeight + Space)), 1, DashboardTile.MostRows));
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        Columns = Math.Clamp((int)((availableSize.Width + Space) / (CellWidth + Space)), 1, DashboardTile.MostColumns);
        Place();
        var bottom = 0;
        for (var index = 0; index < Children.Count; index++)
        {
            Children[index].Measure(Area(_places[index], availableSize.Width).Size);
            bottom = Math.Max(bottom, _places[index].Bottom);
        }

        return new(availableSize.Width, Math.Max(0, (bottom * (CellHeight + Space)) - Space));
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        for (var index = 0; index < Children.Count; index++)
        {
            Children[index].Arrange(Area(_places[index], finalSize.Width));
        }

        return finalSize;
    }

    /// <summary>Determines whether every cell of a place is free.</summary>
    /// <param name="used">Used cells.</param>
    /// <param name="place">Cells of a tile.</param>
    /// <returns>Whether the tile fits.</returns>
    private static bool IsFree(HashSet<PixelPoint> used, PixelRect place)
    {
        for (var row = place.Y; row < place.Bottom; row++)
        {
            for (var column = place.X; column < place.Right; column++)
            {
                if (used.Contains(new(column, row)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Returns the width of a cell.</summary>
    /// <param name="width">Width of the board.</param>
    /// <returns>The width without the space.</returns>
    private double CellSize(double width) => (width - (Space * (Columns - 1))) / Columns;

    /// <summary>Converts cells to a place on the board.</summary>
    /// <param name="cells">Cells.</param>
    /// <param name="width">Width of the board.</param>
    /// <returns>The place.</returns>
    private Rect Area(PixelRect cells, double width)
    {
        var cell = CellSize(width) + Space;
        return new(cells.X * cell, cells.Y * (CellHeight + Space), (cells.Width * cell) - Space, (cells.Height * (CellHeight + Space)) - Space);
    }

    /// <summary>Finds the cells of every tile. A tile never stands before an earlier one.</summary>
    private void Place()
    {
        _places.Clear();
        var used = new HashSet<PixelPoint>();
        var (column, row) = (0, 0);
        foreach (var child in Children)
        {
            var tile = ((TileView)child).Tile;
            var (width, height) = (Math.Min(tile.Width, Columns), tile.Height);
            while (column + width > Columns || !IsFree(used, new(column, row, width, height)))
            {
                column++;
                if (column + width > Columns)
                {
                    (column, row) = (0, row + 1);
                }
            }

            var place = new PixelRect(column, row, width, height);
            _places.Add(place);
            for (var index = 0; index < width * height; index++)
            {
                _ = used.Add(new(column + (index % width), row + (index / width)));
            }

            column += width;
        }
    }
}
