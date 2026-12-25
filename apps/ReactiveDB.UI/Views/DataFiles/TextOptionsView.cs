// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.DataFiles;

/// <summary>Options of a text file with the first rows that they produce.</summary>
internal sealed class TextOptionsView : UserControl, IDisposable
{
    /// <summary>Start of the message about unsuitable options.</summary>
    private const string Misfit = "These options do not fit the file.";

    /// <summary>Type of a column whose values are text or missing.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Rows of the preview.</summary>
    private const int PreviewRows = 50;

    /// <summary>Largest height of the preview.</summary>
    private const double PreviewHeight = 190;

    /// <summary>Smallest window whose dialog keeps the preview in place while the options scroll.</summary>
    private const double PinnedHeight = 600;

    /// <summary>Part of the window that the title, the buttons and the borders of the dialog need.</summary>
    private const double DialogHeight = 170;

    /// <summary>Space for the scroll bar beside the options.</summary>
    private const double ScrollGap = 14;

    /// <summary>Space between the parts.</summary>
    private const double PartGap = 6;

    /// <summary>File with its options.</summary>
    private readonly TextFile _text;

    /// <summary>File dialogs, which the form needs.</summary>
    private readonly Files _files;

    /// <summary>Place of the form.</summary>
    private readonly ContentControl _place = new() { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, Margin = new(0, 0, ScrollGap, 0) };

    /// <summary>Scrolls the form below the preview.</summary>
    private readonly ScrollViewer _scroll = new() { Focusable = false };

    /// <summary>Tells how the rows fit.</summary>
    private readonly TextBlock _status = Build.Text(string.Empty, Palette.Muted);

    /// <summary>First rows.</summary>
    private readonly RowList _rows = new();

    /// <summary>Grid with the first rows.</summary>
    private readonly GridPanel _grid;

    /// <summary>Visible form.</summary>
    private FormView? _form;

    /// <summary>Window with the dialog, or null.</summary>
    private TopLevel? _window;

    /// <summary>Stops the present preview.</summary>
    private CancellationTokenSource? _loading;

    /// <summary>Description of the options of the latest preview.</summary>
    private string _shown = string.Empty;

    /// <summary>Names and types of the latest preview.</summary>
    private List<TextColumn> _columns = [];

    /// <summary>Initializes a new instance of the <see cref="TextOptionsView"/> class.</summary>
    /// <param name="text">File.</param>
    /// <param name="files">File dialogs.</param>
    private TextOptionsView(TextFile text, Files files)
    {
        _text = text;
        _files = files;
        _grid = GridPanel.Create(message => _status.Text = message);
    }

    /// <summary>Gets the message about the preview.</summary>
    internal string Status => _status.Text ?? string.Empty;

    /// <summary>Gets the first rows.</summary>
    internal RowList Rows => _rows;

    /// <summary>Gets a value indicating whether the preview is being read.</summary>
    internal bool IsLoading => _loading is not null;

    /// <summary>Gets or sets the action after the marked options were corrected, or null.</summary>
    internal Action? Corrected { get; set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Stop();
        _form?.Dispose();
        _grid.Dispose();
        _rows.Dispose();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="text">File, whose options are the first values.</param>
    /// <param name="files">File dialogs.</param>
    /// <returns>The view.</returns>
    internal static TextOptionsView Create(TextFile text, Files files)
    {
        var view = new TextOptionsView(text, files);
        var panel = new DockPanel { VerticalSpacing = PartGap };
        var heading = Build.Text("First rows");
        heading.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel);
        AutomationProperties.SetLiveSetting(view._status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(view._grid.Grid, "First rows");
        view._grid.Height = PreviewHeight;
        view._grid.Grid.Show(view._rows);
        view._scroll.Content = view._place;
        panel.Children.Add(Build.Docked(heading, Dock.Top));
        panel.Children.Add(Build.Docked(view._grid, Dock.Top));
        panel.Children.Add(Build.Docked(view._status, Dock.Top));
        panel.Children.Add(view._scroll);
        view.Content = panel;
        view.Fill(text);
        return view;
    }

    /// <summary>Sets every field to the detected options.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Reset() => Fill(_text with { Options = _text.Detected });

    /// <summary>Moves the keyboard to the first option.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void FocusFirst() => _form?.Focus(TextOptionsForm.Delimiter);

    /// <summary>Reads the options that the user chose.</summary>
    /// <returns>The options.</returns>
    /// <exception cref="InputException">A field is not valid.</exception>
    internal TextOptions Read() => _form!.Validate() ? TextOptionsForm.Read(_form.Values) : throw new InputException("Correct the marked field.");

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        _window?.PropertyChanged += OnWindow;
        Fit();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.PropertyChanged -= OnWindow;
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Reads the first rows.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="options">Options.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Columns with the types of their values, rows, the number of lines that are left out, and the error that ended the read, or null.</returns>
    private static async Task<(List<TextColumn> Columns, List<object?[]> Rows, int Rejected, Exception? Error)> LoadAsync(string path, TextOptions options, CancellationToken cancellationToken)
    {
        var columns = new List<TextColumn>();
        var rows = new List<object?[]>();
        var rejected = 0;

        // Types from the whole file need too long for a preview.
        var quick = options with { ReadsAllForTypes = false };
        try
        {
            await foreach (var row in TextStream.ReadAsync(path, quick, _ => rejected++, cancellationToken).ConfigureAwait(false))
            {
                rows.Add(Read(row, columns));
                if (rows.Count == PreviewRows)
                {
                    break;
                }
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The rows before the error show what the options do.
            return (columns, rows, rejected, error);
        }

        return (columns, rows, rejected, null);
    }

    /// <summary>Reads the values of a row and learns the names and types of the columns.</summary>
    /// <param name="row">Row.</param>
    /// <param name="columns">Columns known so far.</param>
    /// <returns>Values.</returns>
    private static object?[] Read(IReadOnlyDictionary<string, object?> row, List<TextColumn> columns)
    {
        var values = new object?[row.Count];
        var index = 0;
        foreach (var (name, value) in row)
        {
            values[index] = value;
            if (index == columns.Count)
            {
                columns.Add(new(name, TypeName(value)));
            }
            else if (columns[index].Type.Length == 0)
            {
                columns[index] = new(name, TypeName(value));
            }

            index++;
        }

        return values;
    }

    /// <summary>Names the SQL type of a value.</summary>
    /// <param name="value">Value, or null.</param>
    /// <returns>The type, or an empty string when it is not known.</returns>
    private static string TypeName(object? value) => value switch
    {
        null => string.Empty,
        bool => "BOOLEAN",
        int or long => "BIGINT",
        double or float => "DOUBLE",
        decimal => "DECIMAL(38,10)",
        DateOnly => "DATE",
        DateTime => "TIMESTAMP",
        TimeOnly or TimeSpan => "TIME",
        _ => TextType,
    };

    /// <summary>Follows the size of the window.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Changed property.</param>
    private void OnWindow(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TopLevel.ClientSizeProperty)
        {
            return;
        }

        Fit();
    }

    /// <summary>Keeps the preview visible in tall windows. In low ones everything scrolls together.</summary>
    private void Fit()
    {
        const double share = 0.25;
        var height = _window?.ClientSize.Height ?? 0;
        var isPinned = height >= PinnedHeight;
        Height = isPinned ? height - DialogHeight : double.NaN;
        _grid.Height = Math.Min(PreviewHeight, Math.Max(height, PinnedHeight) * share);
        _scroll.VerticalScrollBarVisibility = isPinned ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
    }

    /// <summary>Stops the present preview.</summary>
    private void Stop()
    {
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
    }

    /// <summary>Creates the form.</summary>
    /// <param name="text">File with the options to show.</param>
    private void Fill(TextFile text)
    {
        _form?.Dispose();
        _shown = string.Empty;
        var columns = _columns.Count == 0 ? [new TextColumn("name", TextType)] : _columns;
        _form = FormView.Create(new(string.Empty, string.Empty, TextOptionsForm.Fields(text, columns)) { Sql = Preview }, _files, null);
        _form.Corrected = () => Corrected?.Invoke();
        _place.Content = _form;
    }

    /// <summary>Writes the SQL that reads the file, and shows its first rows when the options have changed.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>The SQL.</returns>
    private string Preview(FormValues values)
    {
        var options = TextOptionsForm.Read(values);
        var source = (_text with { Options = options }).Source;
        var shown = $"{options.Encoding} {options.HasHeader} {source}";
        if (shown != _shown)
        {
            _shown = shown;
            _ = ShowAsync(options);
        }

        return $"SELECT * FROM {source}";
    }

    /// <summary>Shows the first rows. A newer preview replaces this one.</summary>
    /// <param name="options">Options.</param>
    /// <returns>Completion of the update.</returns>
    private async Task ShowAsync(TextOptions options)
    {
        Stop();
        var loading = new CancellationTokenSource();
        var token = loading.Token;
        _loading = loading;
        try
        {
            var path = _text.File;
            var (columns, rows, rejected, error) = await Task.Run(() => LoadAsync(path, options, token), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            _columns = columns.ConvertAll(static column => column.Type.Length == 0 ? new(column.Name, TextType) : column);
            _rows.Replace([.. columns.ConvertAll(static column => column.Name)], [.. rows]);
            _status.Text = error is null ? Describe(columns, rows.Count, rejected) : $"{Misfit} {ErrorText.For(error)}";
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // A newer preview or the end of the dialog replaced this one.
            return;
        }
        catch (Exception error)
        {
            _rows.Replace([], []);
            _status.Text = $"{Misfit} {ErrorText.For(error)}";
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                loading.Dispose();
            }
        }
    }

    /// <summary>Describes the preview.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="rejected">Number of lines that do not fit.</param>
    /// <returns>A short text.</returns>
    private string Describe(List<TextColumn> columns, int rows, int rejected)
    {
        var text = rows < PreviewRows ? $"The file has {StatusText.Rows(rows)}" : $"The first {StatusText.Rows(rows)}";
        var left = rejected == 0 ? string.Empty : $" {StatusText.Count(rejected, "line")} did not fit and will be left out.";
        return $"{text} with {StatusText.Count(columns.Count, "column")}.{left}{(_text.Grouping.Length == 0 ? string.Empty : " This is the first file of the group.")}";
    }
}
