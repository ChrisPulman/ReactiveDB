// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Fonts of a diagram. Measuring text with them works on every thread.</summary>
/// <param name="Title">Font of table names.</param>
/// <param name="Text">Font of columns.</param>
internal sealed record DiagramFonts(GridFont Title, GridFont Text)
{
    /// <summary>Size of table names.</summary>
    internal const double TitleSize = 13;

    /// <summary>Size of columns.</summary>
    internal const double TextSize = 12;

    /// <summary>Loads the fonts on the interface thread.</summary>
    /// <returns>The fonts.</returns>
    internal static DiagramFonts Create() => new(new(new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), TitleSize), new(Typeface.Default, TextSize));
}
