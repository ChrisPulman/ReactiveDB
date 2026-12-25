// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace ReactiveDB.UI.Views;

/// <summary>Draws an icon designed on a square grid, so that icons of different shapes line up.</summary>
/// <param name="data">Shape on the design grid.</param>
internal sealed class Glyph(Geometry data) : Control
{
    /// <summary>Identifies the color.</summary>
    internal static readonly StyledProperty<IBrush?> FillProperty = Shape.FillProperty.AddOwner<Glyph>();

    /// <summary>Width and height of the design grid.</summary>
    private const double DesignSize = 24;

    /// <summary>Displayed shape.</summary>
    private Geometry _data = data;

    /// <summary>Initializes static members of the <see cref="Glyph"/> class.</summary>
    static Glyph() => AffectsRender<Glyph>(FillProperty);

    /// <summary>Gets or sets the shape on the design grid.</summary>
    internal Geometry Data
    {
        get => _data;
        set
        {
            _data = value;
            InvalidateVisual();
        }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var scale = Math.Min(Bounds.Width, Bounds.Height) / DesignSize;
        using var state = context.PushTransform(Matrix.CreateScale(scale, scale));
        context.DrawGeometry(GetValue(FillProperty), null, _data);
    }
}
