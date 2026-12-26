// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws a query result and offers the settings of the chart.</summary>
internal sealed class ChartPane : DockPanel, IDisposable
{
    /// <summary>Width from which the settings are always visible.</summary>
    private const double WideWidth = 760;

    /// <summary>Width of the settings.</summary>
    private const double OptionsWidth = 210;

    /// <summary>Space around the settings.</summary>
    private const double Gap = 12;

    /// <summary>Space around the buttons.</summary>
    private const double SmallGap = 6;

    /// <summary>Largest height of the settings in a menu.</summary>
    private const double FlyoutHeight = 380;

    /// <summary>Name of the file types.</summary>
    private const string PictureExtension = ".png";

    /// <summary>Extension of scalable vector graphics.</summary>
    private const string VectorExtension = ".svg";

    /// <summary>Application that shows the result.</summary>
    private readonly AppShell _shell;

    /// <summary>Settings of earlier charts.</summary>
    private readonly ChartMemory _memory;

    /// <summary>Fields that change the chart.</summary>
    private readonly ChartOptions _options = new();

    /// <summary>Place of the settings beside the chart.</summary>
    private readonly ScrollViewer _side;

    /// <summary>Opens the settings when there is no space beside the chart.</summary>
    private readonly Button _open;

    /// <summary>Shows the whole axis again.</summary>
    private readonly Button _reset;

    /// <summary>Reads all rows of the query.</summary>
    private readonly Button _all;

    /// <summary>Calculation and notes about the chart.</summary>
    private readonly WorkLine _work;

    /// <summary>Menu with the settings.</summary>
    private readonly Flyout _flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };

    /// <summary>Drawn result.</summary>
    private ResultContext _context;

    /// <summary>Rows that the application has received.</summary>
    private ChartSource _received;

    /// <summary>Whether the rows have changed while all of them were being read, so that they are read once more.</summary>
    private bool _isOutdated;

    /// <summary>Rows of the chart.</summary>
    private ChartSource _source;

    /// <summary>Rows of the visible chart. They differ from the chosen ones after a problem.</summary>
    private ChartSource _drawn;

    /// <summary>Columns of the result.</summary>
    private ChartColumn[] _columns = [];

    /// <summary>Settings of the chart, or null.</summary>
    private ChartSettings? _settings;

    /// <summary>Part of the axis that the next chart shows, or null for all of it. It is another one than the visible part while a changed setting is calculated.</summary>
    private ChartRange? _range;

    /// <summary>Initializes a new instance of the <see cref="ChartPane"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="context">Result.</param>
    /// <param name="memory">Settings of earlier charts.</param>
    private ChartPane(AppShell shell, ResultContext context, ChartMemory memory)
    {
        _shell = shell;
        _context = context;
        _memory = memory;
        _received = ChartSource.Of(context.Rows);
        _source = _received;
        _drawn = _received;
        _side = new() { Width = OptionsWidth + Gap + Gap, Padding = new(Gap) };
        _work = WorkLine.Create(this, () => _ = View.Focus());
        _open = Build.Action("Chart options", "Choose the type, the axes and the calculation", OpenOptions);
        _reset = Build.Action("Show everything", "Show the whole axis again (0)", ShowAll);
        _all = Build.Action("Use all rows", "Run the query again and read every row. Rows are not kept in memory.", UseAll);
    }

    /// <summary>Gets the control that draws the chart.</summary>
    internal ChartView View { get; } = ChartView.Create();

    /// <summary>Gets the settings of the chart, or null before the first one.</summary>
    internal ChartSettings? Settings => _settings;

    /// <inheritdoc/>
    public void Dispose()
    {
        _isOutdated = false;
        _work.Dispose();
    }

    /// <summary>Creates the view of a result.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="context">Result.</param>
    /// <param name="memory">Settings of earlier charts.</param>
    /// <returns>The view, which starts to read the rows.</returns>
    internal static ChartPane Create(AppShell shell, ResultContext context, ChartMemory memory)
    {
        var pane = new ChartPane(shell, context, memory);
        pane.Arrange();
        _ = pane.StartAsync();
        return pane;
    }

    /// <summary>Draws the rows of a repeated query. The settings, open lists, the selected mark and the visible part stay.</summary>
    /// <param name="context">Result with the same columns. All rows, or a part of the axis, were chosen for one query only.</param>
    internal void Update(ResultContext context)
    {
        var (earlier, isRepeated) = (_received, context.Sql == _context.Sql);
        var isAll = isRepeated && !ReferenceEquals(_source, earlier);
        (_context, _received) = (context, ChartSource.Of(context.Rows));
        _drawn = isRepeated && !ReferenceEquals(_drawn, earlier) ? _drawn : _received;
        _range = isRepeated ? _range : null;
        if (isAll && _work.IsBusy)
        {
            // Reading all rows can take longer than the time until the next change, and would never end if it started again each time.
            _isOutdated = true;
            return;
        }

        if (!isAll)
        {
            _source = _received;
            _isOutdated = false;
            _all.IsVisible = OffersAll();
        }

        _ = StartAsync();
    }

    /// <summary>Copies the chart as a picture.</summary>
    /// <returns>A task that completes when the picture is on the clipboard.</returns>
    internal async Task CopyAsync()
    {
        if (View.Model is not { } model || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            using var bitmap = ChartExport.Bitmap(model, Frame(model), ChartTheme.For(ActualThemeVariant));
            await clipboard.SetBitmapAsync(bitmap);
            _shell.Work.Report("Chart copied as a picture.");
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }
    }

    /// <summary>Saves the chart.</summary>
    /// <param name="path">File with the extension <c>.png</c> or <c>.svg</c>.</param>
    /// <returns>A task that completes when the file is written.</returns>
    internal async Task SaveAsync(string path)
    {
        if (View.Model is not { } model)
        {
            return;
        }

        try
        {
            var theme = ChartTheme.For(ActualThemeVariant);
            var isDrawing = Path.GetExtension(path).Equals(VectorExtension, StringComparison.OrdinalIgnoreCase);
            var content = isDrawing ? Encoding.UTF8.GetBytes(ChartExport.Svg(model, Frame(model), theme)) : ChartExport.Png(model, Frame(model), theme);
            _ = await AtomicFile.WriteIfChangedAsync(path, content, CancellationToken.None);
            _shell.Work.Report($"Chart saved as {Path.GetFileName(path)}.");
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }
    }

    /// <summary>Changes the settings.</summary>
    /// <param name="settings">Settings.</param>
    /// <returns>A task that completes when the chart is visible.</returns>
    internal Task ApplyAsync(ChartSettings settings)
    {
        _settings = settings;
        _memory.Keep(_context.Session, _context.Columns.Current, settings);
        _options.Show(settings, _columns);
        _range = null;
        return DrawAsync();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = e.Handled || (e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } && _work.Cancel());
    }

    /// <summary>Creates the content.</summary>
    private void Arrange()
    {
        var more = Build.IconAction(Icons.More, "More chart actions", static () => { });
        more.Click += (_, _) => Menu().ShowAt(more);
        var buttons = Build.Row(_all, _reset, more);
        var bar = new DockPanel { Margin = new(SmallGap, SmallGap, SmallGap, 0) };
        bar.Children.Add(Build.Docked(buttons, Dock.Right));
        bar.Children.Add(Build.Docked(_open, Dock.Left));
        bar.Children.Add(new Panel());
        _work.Margin = new(Gap, 0, Gap, SmallGap);
        Children.Add(Build.Docked(_side, Dock.Right));
        Children.Add(Build.Docked(bar, Dock.Top));
        Children.Add(Build.Docked(_work, Dock.Bottom));
        Children.Add(View);
        _all.IsVisible = OffersAll();
        _reset.IsVisible = false;
        _options.Changed = settings => _ = ApplyAsync(settings);
        View.RangeChanged = range =>
        {
            _reset.IsVisible = range is not null;
            _range = range;

            // More detail exists only when the marks combine many rows. A chart that is on its way would show the earlier part.
            if (View.Model is { IsCondensed: true } || _work.IsBusy)
            {
                _ = DrawAsync();
            }
        };
        SizeChanged += (_, _) => Fit();
        Fit();
    }

    /// <summary>Tells whether the query has more rows than the application has received, and can run again.</summary>
    /// <returns>Whether to offer all rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool OffersAll() => _context.IsTruncated && SafeQuery.Applies(_context.Session, _context.Sql);

    /// <summary>Places the settings beside the chart when there is space, otherwise in a menu.</summary>
    private void Fit()
    {
        var isWide = Bounds.Width >= WideWidth;
        _side.IsVisible = isWide;
        _open.IsVisible = !isWide;
        if (!isWide || ReferenceEquals(_side.Content, _options))
        {
            return;
        }

        _flyout.Hide();
        if (_flyout.Content is ScrollViewer menu)
        {
            menu.Content = null;
        }

        _flyout.Content = null;
        _side.Content = _options;
    }

    /// <summary>Opens the settings below their button.</summary>
    private void OpenOptions()
    {
        _side.Content = null;
        _flyout.Content ??= new ScrollViewer { Content = _options, MaxHeight = FlyoutHeight, Width = OptionsWidth + Gap, Padding = new(0, 0, Gap, 0) };
        _flyout.ShowAt(_open);
        _ = _options.Kind.Focus();
    }

    /// <summary>Creates the menu.</summary>
    /// <returns>The menu.</returns>
    private MenuFlyout Menu()
    {
        var isReady = View.Model is { IsEmpty: false };
        return new()
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            ItemsSource = new[]
            {
                Build.Command("Copy as a picture", () => CopyAsync().Watch(), isReady),
                Build.Command("Save as PNG…", () => _ = SaveAsAsync(PictureExtension), isReady),
                Build.Command("Save as SVG…", () => _ = SaveAsAsync(VectorExtension), isReady),
                Build.Command("Add to dashboard…", () => _ = _shell.Commands.RunAsync(CommandIds.AddToDashboard), isReady),
            },
        };
    }

    /// <summary>Asks for a file and saves the chart.</summary>
    /// <param name="extension">File type.</param>
    /// <returns>A task that completes when the file is written or the dialog is closed.</returns>
    private async Task SaveAsAsync(string extension)
    {
        if (View.Model is not { } model)
        {
            return;
        }

        var type = extension == PictureExtension ? "PNG picture" : "SVG drawing";
        if (await _shell.Files.SaveAsync("Save chart", ChartInfo.Title(model) + extension, (type, extension)) is { } path)
        {
            await SaveAsync(path);
        }
    }

    /// <summary>Describes a picture of the visible chart.</summary>
    /// <param name="model">Chart.</param>
    /// <returns>Size, title and visible part.</returns>
    private ChartFrame Frame(ChartModel model) => new(View.Bounds.Size, ChartInfo.Title(model), View.Range);

    /// <summary>Reads the query again without a limit.</summary>
    private void UseAll()
    {
        _source = ChartSource.Of(_source.Names, _context.Session, _context.Sql);
        _ = View.Focus();
        _all.IsVisible = false;
        _ = DrawAsync();
    }

    /// <summary>Shows the whole axis. The button disappears, so the keyboard moves to the chart first.</summary>
    private void ShowAll()
    {
        _ = View.Focus();
        View.Zoom(null);
    }

    /// <summary>Learns the columns and draws the chart. The settings of the present chart stay when they fit.</summary>
    /// <returns>A task that completes when the chart is visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task StartAsync() => RunAsync(async (progress, token) =>
    {
        var source = _source;
        var columns = await Task.Run(() => ChartProbe.ReadAsync(source.Names, source.Rows(token), token), token);
        token.ThrowIfCancellationRequested();
        var known = _settings ?? _memory.Find(_context.Session, source.Names);
        _columns = columns;
        _settings = known?.Fits(columns) == true ? known : ChartAdvisor.Suggest(columns);
        if (_settings is not { } settings)
        {
            _work.Text = "This result has no values to draw.";
            return;
        }

        _options.Show(settings, _columns);
        await BuildAsync(settings, progress, token);
    });

    /// <summary>Draws the wanted part of the chart with the present settings.</summary>
    /// <returns>A task that completes when the chart is visible.</returns>
    private Task DrawAsync() => _settings is { } settings ? RunAsync((progress, token) => BuildAsync(settings, progress, token)) : Task.CompletedTask;

    /// <summary>Runs a calculation. When it is stopped or fails, the earlier chart stays and all rows can be read again.</summary>
    /// <param name="work">Calculation.</param>
    /// <returns>A task that completes with the calculation.</returns>
    private async Task RunAsync(Func<IProgress<WorkProgress>, CancellationToken, Task> work)
    {
        await _work.RunAsync(work);
        if (_work.IsBusy)
        {
            return;
        }

        _range = View.Range;
        if (!ReferenceEquals(_drawn, _source))
        {
            _source = _drawn;
            _all.IsVisible = true;
        }

        // Whoever stops the read of all rows does not want the next one. The received rows are drawn at once.
        var isOutdated = _isOutdated && (!_work.IsStopped || ReferenceEquals(_source, _received));
        _isOutdated = false;
        if (isOutdated)
        {
            await StartAsync();
        }
    }

    /// <summary>Computes the chart on a worker thread and shows it.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>A task that completes when the chart is visible.</returns>
    private async Task BuildAsync(ChartSettings settings, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        // A change of the part, of the settings or of the rows starts another calculation.
        var (source, range) = (_source, _range);
        var request = new ChartRequest(source.Rows, _columns, settings) { Range = range, Progress = new RowProgress(progress) };
        var model = await Task.Run(() => ChartBuilder.BuildAsync(request, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        View.Show(model, range);
        _drawn = source;
        _reset.IsVisible = range is not null;
        var part = _context.IsTruncated && ReferenceEquals(source, _received) ? $"Shows the first {model.Rows:N0} rows of the result." : null;
        var columns = _columns.Length < _received.Names.Length ? $"Offers the first {_columns.Length:N0} of {StatusText.Count(_received.Names.Length, "column")}." : null;
        _work.Text = ChartText.Join(model.IsEmpty ? "There are no values to draw. Choose other columns." : null, part, columns, model.Note) ?? string.Empty;
    }
}
