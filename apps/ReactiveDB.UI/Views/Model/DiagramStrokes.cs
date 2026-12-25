// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Pens of one frame. They get wider in a small diagram, so that lines stay visible.</summary>
/// <param name="Plain">Ordinary lines and outlines.</param>
/// <param name="Strong">Lines and outline of the selected table.</param>
/// <param name="Found">Outline of found tables.</param>
/// <param name="Background">Fills the circles on lines.</param>
/// <param name="Zoom">Scale of the diagram.</param>
internal sealed record DiagramStrokes(Pen Plain, Pen Strong, Pen Found, IBrush? Background, double Zoom)
{
    /// <summary>Width of an emphasized line.</summary>
    private const double StrongWidth = 2;

    /// <summary>Creates the pens.</summary>
    /// <param name="colors">Colors.</param>
    /// <param name="zoom">Scale of the diagram.</param>
    /// <returns>The pens.</returns>
    internal static DiagramStrokes Create(DiagramColors colors, double zoom)
    {
        var width = 1 / Math.Min(1, zoom);
        return new(new(colors.Outline, width), new(colors.Accent, StrongWidth * width), new(colors.Found, StrongWidth * width), colors.Background, zoom);
    }
}
