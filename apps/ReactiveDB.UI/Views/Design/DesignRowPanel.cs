// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Arranges the places of a line. Lines with the same width align without knowing each other, so that only visible ones need to exist.</summary>
internal sealed class DesignRowPanel : Panel
{
    /// <summary>Places of the children.</summary>
    private readonly List<DesignCell> _cells = [];

    /// <summary>Places that are shown.</summary>
    private DesignCell _visible;

    /// <summary>Finds the control at a place.</summary>
    /// <param name="cell">Place.</param>
    /// <returns>The control.</returns>
    internal Control this[DesignCell cell] => Children[_cells.IndexOf(cell)];

    /// <summary>Adds a control.</summary>
    /// <param name="cell">Its place.</param>
    /// <param name="control">Control.</param>
    internal void Add(DesignCell cell, Control control)
    {
        _cells.Add(cell);
        Children.Add(control);
    }

    /// <summary>Finds the place of a control.</summary>
    /// <param name="control">Control.</param>
    /// <returns>The place, or none.</returns>
    internal DesignCell Of(Control control)
    {
        var index = Children.IndexOf(control);
        return index < 0 ? DesignCell.None : _cells[index];
    }

    /// <summary>Shows some places.</summary>
    /// <param name="visible">Places.</param>
    internal void Show(DesignCell visible)
    {
        if (visible == _visible)
        {
            return;
        }

        _visible = visible;
        for (var index = 0; index < _cells.Count; index++)
        {
            Children[index].IsVisible = (visible & _cells[index]) != 0;
        }

        InvalidateMeasure();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 0;
        var height = 0D;
        for (var index = 0; index < _cells.Count; index++)
        {
            if ((_visible & _cells[index]) == 0)
            {
                continue;
            }

            Children[index].Measure(new(DesignWidths.Of(_cells[index], _visible, width), double.PositiveInfinity));
            height = Math.Max(height, Children[index].DesiredSize.Height);
        }

        return new(width, height);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = 0D;
        for (var index = 0; index < _cells.Count; index++)
        {
            if ((_visible & _cells[index]) == 0)
            {
                continue;
            }

            var width = DesignWidths.Of(_cells[index], _visible, finalSize.Width);
            Children[index].Arrange(new(left, 0, width, finalSize.Height));
            left += width + DesignWidths.Gap;
        }

        return finalSize;
    }
}
