// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Explains a failure and leads to the place of the mistake.</summary>
internal sealed class ErrorPanel : UserControl
{
    /// <summary>Space between the parts.</summary>
    private const double PartSpacing = 8;

    /// <summary>Size of the explanation.</summary>
    private const double MessageSize = 14;

    /// <summary>Longest original text shown. Copying includes all of it.</summary>
    private const int MaximumOriginal = 2000;

    /// <summary>Space around the panel.</summary>
    private static readonly Thickness PanelMargin = new(16, 14);

    /// <summary>What went wrong.</summary>
    private readonly SelectableTextBlock _message = Build.Paint(
        new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = MessageSize, FontWeight = FontWeight.SemiBold },
        TextBlock.ForegroundProperty,
        Palette.Danger);

    /// <summary>What to do next.</summary>
    private readonly SelectableTextBlock _hint = Build.Paint(new SelectableTextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, Palette.Text);

    /// <summary>Text of the source.</summary>
    private readonly SelectableTextBlock _original = Build.Paint(
        new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = Build.Monospace },
        TextBlock.ForegroundProperty,
        Palette.Muted);

    /// <summary>Selects the mistake in the editor.</summary>
    private readonly Button _show;

    /// <summary>Displayed failure.</summary>
    private ErrorDetails? _details;

    /// <summary>Selects the mistake, or null when its place is not known.</summary>
    private Action? _locate;

    /// <summary>Initializes a new instance of the <see cref="ErrorPanel"/> class.</summary>
    internal ErrorPanel()
    {
        _show = Build.Action("Show in editor", "Select the place of the mistake", () => _locate?.Invoke());
        AutomationProperties.SetLiveSetting(_message, AutomationLiveSetting.Assertive);
        AutomationProperties.SetName(_original, "Original message");
        var parts = new StackPanel { Margin = PanelMargin, Spacing = PartSpacing };
        parts.Children.AddRange([_message, _hint, Build.Row(_show, Build.Action("Copy", "Copy the message and the original text", () => CopyAsync().Watch())), _original]);
        Content = parts;
    }

    /// <summary>Shows a failure.</summary>
    /// <param name="details">Explanation.</param>
    /// <param name="locate">Selects the mistake in the editor, or null when its place is not known.</param>
    internal void Show(ErrorDetails details, Action? locate)
    {
        _details = details;
        _locate = locate;
        _message.Text = details.Message;
        _hint.Text = details.Hint;
        _hint.IsVisible = details.Hint is not null;
        _show.IsVisible = locate is not null;
        _original.Text = details.Original.Length > MaximumOriginal ? $"{details.Original.AsSpan(0, MaximumOriginal)}…" : details.Original;
        _original.IsVisible = details.Original != details.Message;
    }

    /// <summary>Copies the explanation and the original text.</summary>
    /// <returns>Completion of the copy.</returns>
    private Task CopyAsync() => _details is { } details && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard
        ? clipboard.SetTextAsync(string.Join(Environment.NewLine, details.Message, details.Hint, details.Original))
        : Task.CompletedTask;
}
