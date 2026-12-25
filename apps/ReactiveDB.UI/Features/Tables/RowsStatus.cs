// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Shows how many rows there are, how far they are loaded, and why they could not be read. A slow source can be canceled.</summary>
internal sealed class RowsStatus
{
    /// <summary>Status while the first rows are read.</summary>
    private const string Loading = "Loading rows…";

    /// <summary>Status without rows.</summary>
    private const string NotRead = "The rows could not be read.";

    /// <summary>Message after the user stopped the source.</summary>
    private const string Canceled = "Loading was canceled.";

    /// <summary>Time after which a slow source is announced.</summary>
    private static readonly TimeSpan SlowDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>Time between two updates of the waiting time.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);

    /// <summary>Rows with their commands.</summary>
    private readonly DataSection _section;

    /// <summary>View of the section.</summary>
    private readonly TableLayout _view;

    /// <summary>Stops the source.</summary>
    private readonly Action _cancel;

    /// <summary>Waits before a slow source is announced, then counts the time.</summary>
    private readonly DispatcherTimer _slow;

    /// <summary>Time at which the source was asked.</summary>
    private long _started;

    /// <summary>Initializes a new instance of the <see cref="RowsStatus"/> class.</summary>
    /// <param name="section">Rows with their commands.</param>
    /// <param name="view">View of the section.</param>
    /// <param name="cancel">Stops the source.</param>
    internal RowsStatus(DataSection section, TableLayout view, Action cancel)
    {
        _section = section;
        _view = view;
        _cancel = cancel;
        _slow = new(SlowDelay, DispatcherPriority.Background, (_, _) => ShowSlow());
        _slow.Stop();
        view.Cancel.Click += (_, _) => cancel();
    }

    /// <summary>Gets the conditions and the order of the rows on the screen. The present ones differ from them while other rows are loading.</summary>
    internal TableArrangement? Shown { get; private set; }

    /// <summary>Shows that the table is being opened.</summary>
    internal void Start()
    {
        _view.ShowError(null);
        _view.Status.Text = Loading;
        Wait();
    }

    /// <summary>Stops waiting for the source.</summary>
    internal void Stop()
    {
        _slow.Stop();
        _slow.Interval = SlowDelay;
        _view.Elapsed.Text = string.Empty;
        _view.ShowCancel(false);
    }

    /// <summary>Explains why the table could not be opened.</summary>
    /// <param name="error">Failure, or the request of the user to stop.</param>
    /// <param name="again">Button that starts again.</param>
    internal void ShowFailure(Exception error, Button again)
    {
        Stop();
        if (error is OperationCanceledException && _section.Rows is { Rows.Count: not 0 } rows)
        {
            // The table was already open, and its earlier rows stay.
            _view.Status.Text = Describe(rows.Table, rows.Pages.Status.Value);
            _view.ShowNote(null);
            _view.Notice.Show(Canceled, again);
            return;
        }

        _view.Status.Text = NotRead;
        ShowMissing(error, again);
    }

    /// <summary>Shows the number of rows, a failure or a hint.</summary>
    internal void Update()
    {
        if (_section.Rows is not { } rows)
        {
            return;
        }

        var status = rows.Pages.Status.Value;
        var isEmpty = rows.Rows.Count == 0;
        _view.Status.Text = Describe(rows.Table, status);
        if (status.IsLoading)
        {
            _view.ShowError(null);
            Follow(isEmpty);
            return;
        }

        Stop();
        if (status.Error is { } error)
        {
            ShowUnread(error, isEmpty);
            return;
        }

        Shown = _section.Arrangement;
        _view.ShowError(null);
        if (isEmpty)
        {
            ShowEmpty();
            return;
        }

        _view.ShowNote(null);
    }

    /// <summary>Creates the button that shows every row.</summary>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Button CreateAll() => Build.Action("Show all rows", "Remove the conditions, the search and the order", _section.ShowAll);

    /// <summary>Removes earlier messages while rows are loading, and announces a source that stays slow.</summary>
    /// <param name="isEmpty">Whether no earlier rows are visible.</param>
    private void Follow(bool isEmpty)
    {
        var isAnnounced = isEmpty ? _view.Note == Loading : _view.Cancel.IsVisible;
        if (isAnnounced)
        {
            return;
        }

        _view.ShowNote(null);
        _view.ShowCancel(false);
        Wait();
    }

    /// <summary>Starts to count the time, unless it is counted already.</summary>
    private void Wait()
    {
        if (_slow.IsEnabled)
        {
            return;
        }

        _started = TimeProvider.System.GetTimestamp();
        _slow.Start();
    }

    /// <summary>Shows the time and offers to stop a slow source. Rows that were just saved have to be read again.</summary>
    private void ShowSlow()
    {
        var elapsed = TimeProvider.System.GetElapsedTime(_started);
        _view.Elapsed.Text = elapsed < Step ? string.Empty : string.Create(CultureInfo.CurrentCulture, $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}");
        _slow.Interval = Step;
        if (_section.Rows is not { } rows || rows.Rows.Count == 0)
        {
            // The button must stay the same one, because it can have the keyboard.
            if (_view.Note != Loading)
            {
                _view.ShowNote(Loading, Build.Action("Cancel", "Stop loading", _cancel));
            }
        }
        else if (!rows.IsSaving)
        {
            _view.ShowCancel(true);
        }
    }

    /// <summary>Explains an empty table, or conditions that no row meets.</summary>
    private void ShowEmpty()
    {
        var text = $"{_section.Item.Name} has no rows.";
        if (_section.Arrangement.IsFiltered)
        {
            _view.ShowNote("No row meets the conditions.", CreateAll());
        }
        else if (_section.Actions is not null)
        {
            _view.ShowNote(text, Build.Action("Add row", "Add the first row (Insert)", _section.AddRow));
        }
        else
        {
            _view.ShowNote(text);
        }
    }

    /// <summary>Explains why rows could not be read, above the earlier rows or in their place.</summary>
    /// <param name="error">Failure, or the request of the user to stop.</param>
    /// <param name="isEmpty">Whether no earlier rows are visible.</param>
    private void ShowUnread(Exception error, bool isEmpty)
    {
        var again = Build.Action("Try again", "Read the rows again", () =>
        {
            _view.Notice.Hide();
            _section.Rows?.Pages.Retry();
        });
        if (isEmpty)
        {
            var all = CreateAll();
            all.IsVisible = _section.IsArranged;
            ShowMissing(error, again, all);
            return;
        }

        _view.ShowNote(null);
        _view.Notice.Show(error is OperationCanceledException ? Canceled : ErrorText.For(error), again);
    }

    /// <summary>Explains a failure in place of the rows.</summary>
    /// <param name="error">Failure, or the request of the user to stop.</param>
    /// <param name="actions">Buttons.</param>
    private void ShowMissing(Exception error, params ReadOnlySpan<Control> actions)
    {
        if (error is OperationCanceledException)
        {
            _view.ShowError(null);
            _view.ShowNote(Canceled, actions);
            return;
        }

        _view.ShowNote(null);
        _view.ShowError(ErrorText.Describe(error, null), actions);
    }

    /// <summary>Describes the number of rows.</summary>
    /// <param name="table">Table.</param>
    /// <param name="status">What is known.</param>
    /// <returns>Text such as <c>4,000 rows</c>.</returns>
    private string Describe(TableModel table, PageStatus status)
    {
        if (status.Rows == 0 && status.IsLoading)
        {
            return Loading;
        }

        if (status is { Rows: 0, Error: not null })
        {
            return NotRead;
        }

        var parts = new List<string> { Count(table, status) };
        var columns = _view.Panel.Grid.Columns;
        if (columns.All > columns.Count)
        {
            parts.Add($"{StatusText.Count(columns.All - columns.Count, "column")} hidden");
        }

        if (status.IsLoading)
        {
            parts.Add("loading…");
        }

        return string.Join(", ", parts);
    }

    /// <summary>Describes the number of rows as exactly as it is known.</summary>
    /// <param name="table">Table.</param>
    /// <param name="status">What is known.</param>
    /// <returns>Text such as <c>More than 200 rows found</c>.</returns>
    private string Count(TableModel table, PageStatus status)
    {
        var filtered = _section.Arrangement.IsFiltered;
        var count = StatusText.Rows(status.Rows);
        if (!status.IsExact)
        {
            var isEstimate = !filtered && table.Rows is > 0;
            count = isEstimate ? $"About {count}" : $"More than {StatusText.Rows(Math.Max(0, status.Rows - 1))}";
        }

        // The rows of the earlier arrangement stay visible until the new ones arrive.
        return filtered && !status.IsLoading ? $"{count} found" : count;
    }
}
