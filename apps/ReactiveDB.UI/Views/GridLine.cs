// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;

namespace ReactiveDB.UI.Views;

/// <summary>One line of laid out text that can be drawn again without layout.</summary>
internal sealed class GridLine : IDisposable
{
    /// <summary>Glyphs of simple text, or null.</summary>
    private readonly GlyphRun? _glyphs;

    /// <summary>Text that needs shaping or another font, or null.</summary>
    private readonly FormattedText? _text;

    /// <summary>Initializes a new instance of the <see cref="GridLine"/> class from glyphs.</summary>
    /// <param name="glyphs">Glyphs whose baseline is relative to the top left corner.</param>
    /// <param name="size">Line size.</param>
    internal GridLine(GlyphRun glyphs, Size size)
    {
        _glyphs = glyphs;
        Size = size;
    }

    /// <summary>Initializes a new instance of the <see cref="GridLine"/> class from shaped text.</summary>
    /// <param name="text">Text.</param>
    internal GridLine(FormattedText text)
    {
        _text = text;
        Size = new(text.Width, text.Height);
    }

    /// <summary>Gets the line size.</summary>
    internal Size Size { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _glyphs?.Dispose();

    /// <summary>Draws the line.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="brush">Text brush.</param>
    /// <param name="origin">Top left corner.</param>
    internal void Draw(DrawingContext context, IBrush? brush, Point origin)
    {
        if (_text is not null)
        {
            _text.SetForegroundBrush(brush!);
            context.DrawText(_text, origin);
            return;
        }

        using (context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y)))
        {
            context.DrawGlyphRun(brush, _glyphs!);
        }
    }
}
