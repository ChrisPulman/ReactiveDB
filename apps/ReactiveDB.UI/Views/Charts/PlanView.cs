// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Shows how a source answers a query, with warnings and advice.</summary>
internal sealed class PlanView : DockPanel, IDisposable
{
    /// <summary>Largest share of the height for warnings.</summary>
    private const double FindingsShare = 0.45;

    /// <summary>Space around the content.</summary>
    private const double Space = 8;

    /// <summary>Application that opens dialogs.</summary>
    private readonly AppShell _shell;

    /// <summary>Source that runs the query.</summary>
    private readonly IDataSession _session;

    /// <summary>Calculation and its progress.</summary>
    private readonly WorkLine _work;

    /// <summary>Virtualized list of steps.</summary>
    private readonly ListBox _steps = new() { BorderThickness = default, Background = Brushes.Transparent };

    /// <summary>Unchanged text of the source.</summary>
    private readonly TextBox _source = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = Build.Monospace, BorderThickness = default, IsVisible = false };

    /// <summary>Warnings and advice.</summary>
    private readonly StackPanel _findings = new() { Spacing = Space };

    /// <summary>Tells whether the numbers are measured.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty);

    /// <summary>Changes between the steps and the text of the source.</summary>
    private readonly Button _switch;

    /// <summary>Runs the query and measures it.</summary>
    private readonly Button _measure;

    /// <summary>Asks the source, and measures the query when the first argument is true.</summary>
    private Func<bool, CancellationToken, Task<PlanResult>> _read;

    /// <summary>Initializes a new instance of the <see cref="PlanView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="read">Asks the source.</param>
    private PlanView(AppShell shell, IDataSession session, Func<bool, CancellationToken, Task<PlanResult>> read)
    {
        _shell = shell;
        _session = session;
        _read = read;
        _work = WorkLine.Create(this, FocusSteps);
        _measure = Build.Action("Run and measure", "Run the query and measure every step. The rows are not shown.", () => _ = MeasureAsync());
        _switch = Build.Action("Show source text", "Show the unchanged plan of the source", Switch);
    }

    /// <summary>Gets the displayed plan, or null before the first one.</summary>
    internal PlanResult? Plan { get; private set; }

    /// <summary>Gets the list of steps.</summary>
    internal ListBox Steps => _steps;

    /// <summary>Gets a value indicating whether the source is working.</summary>
    internal bool IsBusy => _work.IsBusy;

    /// <summary>Gets the text below the plan.</summary>
    internal string Note => _work.Text;

    /// <summary>Gets the areas visited by F6.</summary>
    internal IReadOnlyList<Control> Areas => [_steps, _findings];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _work.Dispose();

    /// <summary>Creates the view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The view, which starts to ask the source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static PlanView Create(AppShell shell, IDataSession session, string sql) =>
        Create(shell, session, (isMeasured, token) => PlanReader.ReadAsync(session, sql, isMeasured, token), PlanReader.CanMeasure(session));

    /// <summary>Creates the view of a plan that is not about a statement of the user.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="read">Asks the source, and measures the query when the first argument is true.</param>
    /// <param name="canMeasure">Whether the source can measure the query.</param>
    /// <returns>The view, which starts to ask the source.</returns>
    internal static PlanView Create(AppShell shell, IDataSession session, Func<bool, CancellationToken, Task<PlanResult>> read, bool canMeasure)
    {
        var view = new PlanView(shell, session, read);
        view._measure.IsVisible = canMeasure;
        view.Arrange();
        _ = view.ReadAsync(false);
        return view;
    }

    /// <summary>Explains another query.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>A task that completes when the plan is visible.</returns>
    internal Task ExplainAsync(string sql)
    {
        _read = (isMeasured, token) => PlanReader.ReadAsync(_session, sql, isMeasured, token);
        return ReadAsync(false);
    }

    /// <summary>Runs the query and measures every step.</summary>
    /// <returns>A task that completes when the plan is visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task MeasureAsync() => ReadAsync(true);

    /// <summary>Moves the keyboard to the first step, or to the visible text of the source.</summary>
    internal void FocusSteps()
    {
        // The steps of a new plan have no rows before layout.
        UpdateLayout();
        if (_source.IsVisible)
        {
            _ = _source.Focus();
            return;
        }

        if (_steps.ContainerFromIndex(Math.Max(0, _steps.SelectedIndex)) is not { } row || !row.Focus(NavigationMethod.Tab))
        {
            _ = _steps.Focus();
        }
    }

    /// <summary>Stops a running query.</summary>
    /// <param name="key">Pressed key.</param>
    /// <returns>Whether the view used the key.</returns>
    internal bool HandleKey(Key key) => key is Key.Escape && _work.Cancel();

    /// <summary>Applies a suggested change after the user has seen its SQL.</summary>
    /// <param name="advice">Suggested change.</param>
    /// <returns>A task that completes when the new plan is visible or the dialog is closed.</returns>
    internal async Task ApplyAsync(PlanAdvice advice)
    {
        var isIndex = advice.Columns.Count != 0;
        var form = isIndex ? PlanAdviceForm.Index(_session, advice) : PlanAdviceForm.Statistics(_session, advice);
        if (await FormDialog.ShowAsync(_shell, form) is null)
        {
            return;
        }

        _shell.Work.Report(isIndex ? $"Created an index on {advice.Table.Item.Name}." : $"Updated the statistics of {advice.Table.Item.Name}.");
        await ReadAsync(Plan is { IsMeasured: true });
        if (isIndex)
        {
            await _shell.RefreshAsync(_session);
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Only the page of a plan passes on the keys that nobody used. The page of a query does not.
        e.Handled = e.Handled || (e.KeyModifiers is KeyModifiers.None && HandleKey(e.Key));
    }

    /// <summary>Creates the content.</summary>
    private void Arrange()
    {
        _steps.ItemTemplate = new FuncDataTemplate<PlanLine>(static (line, _) => line is null ? new Panel() : PlanRow.Create(line.Node, line.Depth, line.Total));
        _steps.ContainerPrepared += (_, e) =>
        {
            if (_steps.ItemsSource is IReadOnlyList<PlanLine> lines && e.Index < lines.Count)
            {
                AutomationProperties.SetName(e.Container, PlanText.Accessible(lines[e.Index].Node, lines[e.Index].Depth));
            }
        };
        AutomationProperties.SetName(_steps, "Steps of the query");
        AutomationProperties.SetName(_source, "Plan text of the source");

        _switch.IsEnabled = false;
        var again = Build.IconAction(ChartIcons.Refresh, "Explain again", () => _ = ReadAsync(false));
        var bar = new DockPanel { Margin = new(Space, Build.Gap), HorizontalSpacing = Space };
        bar.Children.Add(Build.Docked(Build.Row(_measure, _switch, again), Dock.Right));
        _summary.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(_summary);
        _work.Margin = new(Space, 0, Space, Build.Gap);
        var findings = new ScrollViewer { Content = _findings, Margin = new(Space, 0, Space, Space) };
        SizeChanged += (_, _) => findings.MaxHeight = Bounds.Height * FindingsShare;
        Children.Add(Build.Docked(bar, Dock.Top));
        Children.Add(Build.Docked(findings, Dock.Top));
        Children.Add(Build.Docked(_work, Dock.Bottom));
        Children.Add(new Panel { Children = { _steps, _source } });
    }

    /// <summary>Asks the source.</summary>
    /// <param name="isMeasured">Whether to run the query.</param>
    /// <returns>A task that completes when the plan is visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task ReadAsync(bool isMeasured) => _work.RunAsync(async (_, token) =>
    {
        var read = _read;
        var plan = await Task.Run(() => read(isMeasured, token), token);
        token.ThrowIfCancellationRequested();
        Show(plan);
    });

    /// <summary>Displays a plan.</summary>
    /// <param name="plan">Plan.</param>
    private void Show(PlanResult plan)
    {
        Plan = plan;
        var total = plan.Nodes.Count == 1 ? plan.Nodes[0].Milliseconds ?? plan.Milliseconds : plan.Milliseconds;
        var lines = new List<PlanLine>();
        foreach (var (node, depth) in plan.Flatten())
        {
            lines.Add(new(node, depth, total));
        }

        _steps.ItemsSource = lines;
        _source.Text = plan.Source;
        _switch.IsEnabled = plan.Source.Length != 0;
        _summary.Text = PlanText.Summary(plan);
        _work.Text = plan.Note ?? string.Empty;
        _findings.Children.Clear();
        foreach (var finding in plan.Findings)
        {
            _findings.Children.Add(Finding(finding));
        }

        if (plan.Findings.Count == 0 && plan.Nodes.Count != 0)
        {
            _findings.Children.Add(Build.Text("No slow steps found.", Palette.Muted));
        }
    }

    /// <summary>Creates the line of a finding.</summary>
    /// <param name="finding">Warning or advice.</param>
    /// <returns>Shape, sentence and action.</returns>
    private DockPanel Finding(PlanFinding finding)
    {
        var line = new DockPanel { HorizontalSpacing = Build.Gap };
        var icon = Build.Icon(finding.IsProblem ? ChartIcons.Warning : ChartIcons.Advice, finding.IsProblem ? Palette.Changed : Palette.Muted);
        icon.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(Build.Docked(icon, Dock.Left));
        if (finding.Advice is { } advice && CanChange(advice.Table))
        {
            var button = advice.Columns.Count == 0
                ? Build.Action("Update statistics…", "Let the source count the values again", () => _ = ApplyAsync(advice))
                : Build.Action("Create index…", $"Review and create an index on {string.Join(", ", advice.Columns)}", () => _ = ApplyAsync(advice));
            button.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(Build.Docked(button, Dock.Right));
        }

        var text = Build.Text(finding.Text);
        text.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(text);
        return line;
    }

    /// <summary>Determines whether the user can change a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns><see langword="false"/> for sources that only allow reads.</returns>
    private bool CanChange(TableModel table) =>
        !table.Item.IsReadOnly && table.ReadOnlyReason is null && _session is NativeSession { IsReadOnly: false } or ProviderSession { IsReadOnly: false };

    /// <summary>Changes between the steps and the text of the source.</summary>
    private void Switch()
    {
        _source.IsVisible = !_source.IsVisible;
        _steps.IsVisible = !_source.IsVisible;
        _switch.Content = _source.IsVisible ? "Show steps" : "Show source text";
    }
}
