// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Covers a diagram while it is loading, empty or cannot be shown.</summary>
internal sealed class DiagramMessage : UserControl
{
    /// <summary>Widest text.</summary>
    private const double TextWidth = 420;

    /// <summary>What happens.</summary>
    private readonly TextBlock _text = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Moves while something is loading.</summary>
    private readonly ProgressBar _progress = new() { IsIndeterminate = true };

    /// <summary>Explains a failure.</summary>
    private readonly ErrorPanel _error = new();

    /// <summary>Repeats or stops the work.</summary>
    private readonly Button _action;

    /// <summary>What the button does.</summary>
    private Action? _click;

    /// <summary>Initializes a new instance of the <see cref="DiagramMessage"/> class.</summary>
    internal DiagramMessage()
    {
        _action = Build.Action(string.Empty, string.Empty, () => _click?.Invoke());
        _action.HorizontalAlignment = HorizontalAlignment.Center;
        _text.TextAlignment = Avalonia.Media.TextAlignment.Center;
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(_progress, "Loading");
        var parts = new StackPanel { Spacing = Build.Gap, MaxWidth = TextWidth, VerticalAlignment = VerticalAlignment.Center };
        parts.Children.AddRange([_text, _progress, _error, _action]);
        Content = Build.Paint(new Border { Child = parts }, Border.BackgroundProperty, Palette.Chrome);
    }

    /// <summary>Hides the message.</summary>
    internal void Clear() => IsVisible = false;

    /// <summary>Shows that something is loading.</summary>
    /// <param name="text">What is loading.</param>
    /// <param name="cancel">Stops it.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowLoading(string text, Action cancel) => Show(text, "Cancel", "Stop reading", cancel, true);

    /// <summary>Changes the text while something is loading.</summary>
    /// <param name="text">Progress.</param>
    internal void Report(string text) => _text.Text = _progress.IsVisible ? text : _text.Text;

    /// <summary>Shows why there is nothing to see.</summary>
    /// <param name="text">Explanation.</param>
    /// <param name="action">Name of the action.</param>
    /// <param name="tip">What the action does.</param>
    /// <param name="click">Action.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowText(string text, string action, string tip, Action click) => Show(text, action, tip, click, false);

    /// <summary>Shows a failure.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="retry">Tries again.</param>
    internal void ShowError(Exception error, Action retry)
    {
        Show(string.Empty, "Try again", "Read the tables again", retry, false);
        _error.Show(ErrorText.Describe(error, null), null);
        _error.IsVisible = true;
    }

    /// <summary>Shows a text with an action.</summary>
    /// <param name="text">Text.</param>
    /// <param name="action">Name of the action.</param>
    /// <param name="tip">What the action does.</param>
    /// <param name="click">Action.</param>
    /// <param name="loading">Whether to show that work is going on.</param>
    private void Show(string text, string action, string tip, Action click, bool loading)
    {
        _click = click;
        _text.Text = text;
        _text.IsVisible = text.Length != 0;
        _action.Content = action;
        ToolTip.SetTip(_action, tip);
        _progress.IsVisible = loading;
        _error.IsVisible = false;
        IsVisible = true;
    }
}
