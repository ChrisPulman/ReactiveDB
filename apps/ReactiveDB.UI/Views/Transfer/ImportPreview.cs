// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>Shows the first rows of an import and explains values that do not fit.</summary>
internal sealed class ImportPreview : UserControl, IDisposable
{
    /// <summary>Height of the grid.</summary>
    private const double GridHeight = 230;

    /// <summary>Rows of the grid.</summary>
    private readonly RowList _rows = new();

    /// <summary>Grid of the rows.</summary>
    private readonly GridPanel _panel;

    /// <summary>State below the grid.</summary>
    private readonly TextBlock _status = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Initializes a new instance of the <see cref="ImportPreview"/> class.</summary>
    /// <param name="report">Reports copied values.</param>
    private ImportPreview(Action<string> report) => _panel = GridPanel.Create(report);

    /// <inheritdoc/>
    public void Dispose()
    {
        _panel.Dispose();
        _rows.Dispose();
    }

    /// <summary>Creates the preview.</summary>
    /// <param name="report">Reports copied values.</param>
    /// <returns>The preview.</returns>
    internal static ImportPreview Create(Action<string> report)
    {
        var view = new ImportPreview(report);
        view._panel.Height = GridHeight;
        AutomationProperties.SetName(view._panel.Grid, "Preview");
        AutomationProperties.SetLiveSetting(view._status, AutomationLiveSetting.Polite);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([view._status, view._panel]);
        view.Content = layout;
        view._panel.Grid.Show(view._rows);
        return view;
    }

    /// <summary>Shows a message above the grid.</summary>
    /// <param name="text">Message.</param>
    /// <param name="isProblem">Whether something is wrong.</param>
    internal void Tell(string text, bool isProblem = false)
    {
        _status.Text = text;
        _ = Build.Paint(_status, TextBlock.ForegroundProperty, isProblem ? Palette.Danger : Palette.Muted);
    }

    /// <summary>Shows rows.</summary>
    /// <param name="sample">Converted rows, or null to clear the grid.</param>
    /// <param name="total">Number of rows, or null when it is not known.</param>
    internal void Show(ImportSample? sample, long? total)
    {
        _panel.Grid.Marks = sample is null ? null : new InvalidCells(sample.Invalid);
        if (sample is null)
        {
            _rows.Replace([], []);
            return;
        }

        _rows.Replace(sample.Columns, sample.Rows);
        _panel.Grid.Show(_rows, true);

        if (sample.First is { } problem)
        {
            Tell($"{sample.Problems:N0} of the first {StatusText.Rows(sample.Examined)} {(sample.Problems == 1 ? "does" : "do")} not fit. {problem.Text}", true);
            return;
        }

        var shown = sample.Rows.Length == ImportSample.ShownRows ? $"First {ImportSample.ShownRows:N0} rows" : StatusText.Rows(sample.Rows.Length);
        var all = total is > ImportSample.ShownRows ? $" of {total:N0}" : string.Empty;
        Tell($"{shown}{all} as {(sample.Rows.Length == 1 ? "it" : "they")} will be stored");
    }
}
