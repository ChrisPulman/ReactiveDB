// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Shows short SQL texts in dialogs.</summary>
internal static class CodeSample
{
    /// <summary>Longest text that is shown.</summary>
    private const int Length = 4000;

    /// <summary>Longest text of a line in a list.</summary>
    private const int LineLength = 120;

    /// <summary>Creates a text that can be selected and copied.</summary>
    /// <param name="sql">SQL.</param>
    /// <returns>The text, shortened when it is long.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SelectableTextBlock Create(string sql) => Build.Paint(
        new SelectableTextBlock
        {
            Text = sql.Length <= Length ? sql : $"{sql.AsSpan(0, Length)}…",
            FontFamily = Build.Monospace,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Left,
        },
        TemplatedControl.ForegroundProperty,
        Palette.Text);

    /// <summary>Joins the start of a script to one line.</summary>
    /// <param name="sql">SQL.</param>
    /// <returns>The line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Line(string sql) => string.Join(' ', sql[..Math.Min(sql.Length, LineLength)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
