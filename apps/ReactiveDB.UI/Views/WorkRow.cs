// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Shows one running operation with its progress and a Cancel button.</summary>
internal sealed class WorkRow : UserControl
{
    /// <summary>Width of the progress indicator.</summary>
    private const double ProgressWidth = 110;

    /// <summary>Largest width of the name before it is shortened.</summary>
    private const double TextWidth = 340;

    /// <summary>Progress indicator.</summary>
    private readonly ProgressBar _progress = new() { Maximum = 1, MinWidth = ProgressWidth, Width = ProgressWidth };

    /// <summary>Name of the operation, which gives way when there is little space.</summary>
    private readonly TextBlock _text = Build.Label(string.Empty);

    /// <summary>Progress and time, which are never shortened.</summary>
    private readonly TextBlock _detail = Build.Label(string.Empty);

    /// <summary>Stops the operation.</summary>
    private readonly Button _cancel;

    /// <summary>Initializes a new instance of the <see cref="WorkRow"/> class.</summary>
    /// <param name="cancel">Stops the displayed operation.</param>
    private WorkRow(Action<WorkRow> cancel) => _cancel = Build.TipAbove(Build.Action("Cancel", "Stop this operation", () => cancel(this)));

    /// <summary>Gets the displayed operation, or null before the first one.</summary>
    internal WorkItem? Item { get; private set; }

    /// <summary>Gets a value indicating whether the pointer or the keyboard is on the Cancel button.</summary>
    internal bool IsAimedAt => _cancel.IsPointerOver || _cancel.IsFocused;

    /// <summary>Creates a row.</summary>
    /// <param name="cancel">Stops the displayed operation. The caller then shows it again.</param>
    /// <returns>The row, which shows nothing before <see cref="Show"/>.</returns>
    internal static WorkRow Create(Action<WorkRow> cancel)
    {
        var row = new WorkRow(cancel);
        row._text.MaxWidth = TextWidth;
        var layout = new DockPanel { HorizontalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(row._cancel, Dock.Right));
        layout.Children.Add(Build.Docked(row._progress, Dock.Left));
        layout.Children.Add(Build.Docked(row._detail, Dock.Right));
        layout.Children.Add(row._text);
        row.Content = layout;
        return row;
    }

    /// <summary>Displays the latest progress of an operation.</summary>
    /// <param name="item">Operation.</param>
    internal void Show(WorkItem item)
    {
        Item = item;
        var progress = item.Progress;
        var name = item.IsCanceling ? $"Canceling: {item.Text}" : item.Text;
        _text.Text = name;
        _detail.Text = progress?.Text is { Length: > 0 } text ? $"{text}, {StatusText.Duration(item.Elapsed)}" : StatusText.Duration(item.Elapsed);
        _cancel.IsEnabled = !item.IsCanceling;
        AutomationProperties.SetName(_cancel, $"Cancel: {item.Text}");
        AutomationProperties.SetName(_progress, item.Text);
        ToolTip.SetTip(_text, name);
        _progress.IsIndeterminate = progress?.Fraction is null;
        _progress.Value = progress?.Fraction ?? 0;
    }
}
