// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Colors of an editor that follow the theme.</summary>
internal sealed class CodeColors
{
    /// <summary>Palette entry of each kind of token.</summary>
    private static readonly (CodeTokenKind Kind, string Key)[] Tokens =
    [
        (CodeTokenKind.Word, Palette.Text),
        (CodeTokenKind.Keyword, Palette.Keyword),
        (CodeTokenKind.Function, Palette.Function),
        (CodeTokenKind.Type, Palette.Type),
        (CodeTokenKind.Number, Palette.Number),
        (CodeTokenKind.Text, Palette.Quoted),
        (CodeTokenKind.Name, Palette.Text),
        (CodeTokenKind.Comment, Palette.Muted),
        (CodeTokenKind.Parameter, Palette.Parameter),
        (CodeTokenKind.Symbol, Palette.Text),
    ];

    /// <summary>Palette entries of everything else.</summary>
    private static readonly string[] Others =
        [Palette.Surface, Palette.Stripe, Palette.Line, Palette.Text, Palette.Muted, Palette.Accent, Palette.Selection, Palette.Danger, Palette.Border, Palette.Match];

    /// <summary>Brush of each palette entry.</summary>
    private readonly Dictionary<string, IBrush?> _brushes = [];

    /// <summary>Gets the brush of each kind of token.</summary>
    internal IBrush?[] Text { get; } = new IBrush?[Tokens.Length];

    /// <summary>Gets a brush.</summary>
    /// <param name="key">Palette entry.</param>
    internal IBrush? this[string key] => _brushes.GetValueOrDefault(key);

    /// <summary>Creates colors without brushes.</summary>
    /// <returns>The colors.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static CodeColors Create() => new();

    /// <summary>Reads the brushes from the theme of a control and again whenever they change.</summary>
    /// <param name="owner">Control.</param>
    /// <param name="changed">Called after a change.</param>
    internal void Follow(Control owner, Action changed)
    {
        owner.ResourcesChanged += (_, _) => Read(owner, changed);
        owner.ActualThemeVariantChanged += (_, _) => Read(owner, changed);
        owner.AttachedToVisualTree += (_, _) => Read(owner, changed);
    }

    /// <summary>Reads every brush.</summary>
    /// <param name="owner">Control.</param>
    /// <param name="changed">Called when a brush is another one.</param>
    private void Read(Control owner, Action changed)
    {
        var isChanged = false;
        foreach (var key in Others)
        {
            isChanged |= Read(owner, key);
        }

        foreach (var (kind, key) in Tokens)
        {
            isChanged |= Read(owner, key);
            Text[(int)kind] = this[key];
        }

        if (isChanged)
        {
            changed();
        }
    }

    /// <summary>Reads one brush.</summary>
    /// <param name="owner">Control.</param>
    /// <param name="key">Palette entry.</param>
    /// <returns>Whether it is another one.</returns>
    private bool Read(Control owner, string key)
    {
        var brush = owner.TryFindResource(key, owner.ActualThemeVariant, out var resource) ? resource as IBrush : null;
        var isChanged = !ReferenceEquals(brush, this[key]);
        _brushes[key] = brush;
        return isChanged;
    }
}
