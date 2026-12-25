// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Shows how two structures differ and changes one of them to match the other.</summary>
internal sealed class ComparePage : IPage
{
    /// <summary>Kind of these pages.</summary>
    private const string Kind = "compare";

    /// <summary>Space around the parts.</summary>
    private const double Space = 12;

    /// <summary>The application.</summary>
    private readonly AppShell _shell;

    /// <summary>Compares the structures.</summary>
    private readonly LoadPanel<StructureComparison> _panel;

    /// <summary>Lists the differences.</summary>
    private readonly DifferenceList _list = DifferenceList.Create();

    /// <summary>Tells which structure changes.</summary>
    private readonly TextBlock _heading = Build.Text(string.Empty);

    /// <summary>Remark about the comparison.</summary>
    private readonly TextBlock _note = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Number of chosen differences.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Buttons that use the script.</summary>
    private readonly WrapPanel _uses = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Closes the page together with the other source.</summary>
    private readonly IDisposable _removed;

    /// <summary>The latest review.</summary>
    private readonly SingleWork _review;

    /// <summary>Structure to match.</summary>
    private CompareSide _source;

    /// <summary>Structure to change.</summary>
    private CompareSide _target;

    /// <summary>The latest comparison, or null.</summary>
    private StructureComparison? _comparison;

    /// <summary>Whether the page was closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="ComparePage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Structure to match.</param>
    /// <param name="target">Structure to change.</param>
    /// <param name="key">Key of the page.</param>
    private ComparePage(AppShell shell, CompareSide source, CompareSide target, string key)
    {
        _shell = shell;
        _review = new(shell.Steps);
        (_source, _target) = (source, target);
        Key = key;
        Title = new(new("Compare structure", target.Session.Name));
        _list.Changed = ShowChoice;
        _panel = new("Comparing…", (progress, token) => StructureComparison.ReadAsync(_source, _target, progress, token), Show, shell.Work.Report) { IsLong = true };
        Layout = CreateLayout();

        // The application closes the pages of a source that is closed, and only knows the source that this page changes.
        _removed = shell.Sources.Removed.Subscribe(session => _ = ReferenceEquals(session, _source.Session) ? shell.Pages.CloseAsync(this) : Task.CompletedTask);
    }

    /// <inheritdoc/>
    public Control View => _panel.View;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _target.Session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <summary>Gets the content.</summary>
    private DockPanel Layout { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;
        _removed.Dispose();
        await _panel.DisposeAsync();
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _panel.Focus(() =>
    {
        if (_list.HasDifferences)
        {
            _list.FocusList();
        }
        else
        {
            _ = FocusFinder.Focus(Layout);
        }
    });

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Avalonia.Input.Key.F5 || modifiers != KeyModifiers.None)
        {
            return false;
        }

        _ = _panel.LoadAsync();
        return true;
    }

    /// <summary>Opens the comparison of two structures, or shows it when it is already open.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Structure to match.</param>
    /// <param name="target">Structure to change.</param>
    internal static void Open(AppShell shell, CompareSide source, CompareSide target)
    {
        var key = $"{PageKey.Of(Kind, source.Session, source.Scope)}|{PageKey.Of(Kind, target.Session, target.Scope)}";
        var page = shell.Pages.Open(key, () => new ComparePage(shell, source, target, key), target.Session);
        _ = page._panel.LoadAsync();
    }

    /// <summary>Joins the steps.</summary>
    /// <param name="comparison">Comparison that the steps were written for.</param>
    /// <param name="steps">Steps.</param>
    /// <returns>The script.</returns>
    private static string Script(StructureComparison comparison, IReadOnlyList<DesignStep> steps) =>
        $"-- Changes {comparison.Target.Title} to match {comparison.Source.Title}\n{comparison.Target.Session.Dialect.Script(steps)}";

    /// <summary>Creates the content.</summary>
    /// <returns>The content.</returns>
    private DockPanel CreateLayout()
    {
        var same = new CheckBox { Content = "Show what is the same" };
        same.IsCheckedChanged += (_, _) => _list.ShowSame(same.IsChecked == true);
        var actions = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        actions.Children.AddRange(
        [
            Build.Action("Swap", "Change the other structure instead", Swap),
            Build.Action("Compare again", "Read both structures again (F5)", () => _ = _panel.LoadAsync()),
            Build.Action("Choose all", "Choose every difference, also those that delete tables", () => _list.ChooseAll(true)),
            Build.Action("Choose none", "Take every choice back", () => _list.ChooseAll(false)),
            same,
        ]);
        var header = new StackPanel { Spacing = Build.Gap, Margin = new(Space) };
        header.Children.AddRange([_heading, _note, actions]);
        var footer = new StackPanel { Spacing = Build.Gap, Margin = new(Space) };
        footer.Children.AddRange([_summary, _uses]);
        var layout = new DockPanel();
        layout.Children.AddRange([Build.Docked(header, Dock.Top), Build.Docked(footer, Dock.Bottom), _list]);
        return layout;
    }

    /// <summary>Shows a comparison.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <returns>The content.</returns>
    private DockPanel Show(StructureComparison comparison)
    {
        _comparison = comparison;
        var (source, target) = (comparison.Source, comparison.Target);
        _heading.Text = $"What has to change in {target.Title} to match {source.Title}";
        var reason = target.Reason is { } text ? $"{target.Title} cannot be changed here. {text}" : null;
        _note.Text = $"{comparison.Note} {reason}".Trim();
        _note.IsVisible = _note.Text.Length != 0;
        ShowUses();
        _list.Show(comparison.Differences);
        return Layout;
    }

    /// <summary>Shows the buttons that the changed structure supports.</summary>
    private void ShowUses()
    {
        _uses.Children.Clear();
        if ((_target.Session.Dialect.Features & DialectFeatures.Design) == 0)
        {
            return;
        }

        if (_target.Reason is null)
        {
            var review = Build.Action("Review changes…", "Show the steps before anything changes", () => _ = ReviewAsync());
            Build.Emphasize(review);
            _uses.Children.Add(review);
        }

        _uses.Children.Add(Build.Action("Save script…", "Save the SQL script as a file", () => _ = SaveAsync()));
        if (_shell.OpenEditor is { } open)
        {
            _uses.Children.Add(Build.Action("Open in editor", "Continue with the SQL script in the editor", () => _ = OpenAsync(open)));
        }
    }

    /// <summary>Counts the chosen differences.</summary>
    private void ShowChoice()
    {
        var chosen = _list.Chosen.Count;
        var count = _comparison is null ? 0 : DesignEdits.Without(_comparison.Differences, static difference => difference.Kind is DifferenceKind.Same).Count;
        _summary.Text = count == 0 ? "Both structures are the same." : $"Chosen: {chosen:N0} of {count:N0} tables and views that differ.";
        _uses.IsEnabled = chosen != 0;
    }

    /// <summary>Changes the other structure.</summary>
    private void Swap()
    {
        (_source, _target) = (_target, _source);
        Title.Value = Title.Value with { Source = _target.Session.Name };
        _ = _panel.LoadAsync();
    }

    /// <summary>Writes the steps for the chosen differences. Choices that change while the source is asked are part of them too.</summary>
    /// <returns>The steps with the differences and the comparison that they belong to, or null when there is nothing to use.</returns>
    private async Task<(StructureComparison Comparison, IReadOnlyList<StructureDifference> Chosen, IReadOnlyList<DesignStep> Steps)?> WriteAsync()
    {
        var target = _target;
        while (true)
        {
            var (comparison, chosen) = (_comparison!, _list.Chosen);
            var (_, steps) = await _shell.Work.RunAsync("Writing the script", token => comparison.WriteAsync(chosen, token));
            if (steps is null || !IsTarget(target))
            {
                return null;
            }

            if (!IsChosen(chosen))
            {
                continue;
            }

            if (steps.Count != 0)
            {
                return (comparison, chosen, steps);
            }

            _shell.Work.Report("There is nothing left to change.");
            return null;
        }
    }

    /// <summary>Reports whether the page still shows the choices that steps were written for.</summary>
    /// <param name="chosen">Differences of the steps.</param>
    /// <returns>Whether the same differences of the same comparison are chosen.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsChosen(IReadOnlyList<StructureDifference> chosen) => chosen.SequenceEqual(_list.Chosen);

    /// <summary>Checks that the direction is still the same, and says so when it is not.</summary>
    /// <param name="target">Structure that steps were written for.</param>
    /// <returns>Whether the page still changes this structure.</returns>
    private bool IsTarget(CompareSide target)
    {
        if (ReferenceEquals(_target, target))
        {
            return true;
        }

        _shell.Work.Report("The direction was swapped in the meantime. Check the chosen differences, and try again.");
        return false;
    }

    /// <summary>Shows the steps and runs them. One review is open at a time.</summary>
    /// <returns>Completion of the review.</returns>
    private async Task ReviewAsync()
    {
        CompareSide? changed = null;
        await _review.RunAsync(async () => changed = await TryReviewAsync());
        if (changed is null)
        {
            return;
        }

        // The differences are out of date now, so they disappear before the other pages follow.
        var comparing = LoadAsync();
        await DesignChange.ShowAllAsync(_shell, changed.Session);
        _shell.Work.Report($"Changed {changed.Title}.");
        await comparing;
    }

    /// <summary>Shows the steps and runs them. Steps for choices that changed before the window opened are written again.</summary>
    /// <returns>The structure that was changed, or null when nothing ran.</returns>
    private async Task<CompareSide?> TryReviewAsync()
    {
        while (true)
        {
            var expected = _target;
            if (await WriteAsync() is not { } script || _isClosed)
            {
                return null;
            }

            var isOutdated = false;
            var target = script.Comparison.Target;
            var isDone = await DesignReview.ShowAsync(_shell, Request(script.Comparison, script.Steps) with
            {
                Question = async () =>
                {
                    var canChange = await DesignChange.CanChangeAllAsync(_shell, target.Session) && !_isClosed && IsTarget(expected);
                    isOutdated = canChange && !IsChosen(script.Chosen);
                    return canChange && !isOutdated;
                },
            });
            if (!isOutdated)
            {
                return isDone ? target : null;
            }
        }
    }

    /// <summary>Describes the review.</summary>
    /// <param name="comparison">Comparison that the steps were written for.</param>
    /// <param name="steps">Steps.</param>
    /// <returns>The description.</returns>
    private ReviewRequest Request(StructureComparison comparison, IReadOnlyList<DesignStep> steps)
    {
        var (source, target) = (comparison.Source, comparison.Target);
        var losesData = DesignReview.LosesData(steps);
        return new(target.Session, $"Change {target.Title}?", "Run all steps", steps)
        {
            Text = $"Afterwards the chosen tables match {source.Title}.",
            IsDanger = losesData,
            TypeToConfirm = losesData ? target.Scope?.Name ?? target.Session.Name : null,
            Reload = LoadAsync,
        };
    }

    /// <summary>Compares again, unless the page was closed in the meantime.</summary>
    /// <returns>Completion of the comparison.</returns>
    private Task LoadAsync() => _isClosed ? Task.CompletedTask : _panel.LoadAsync();

    /// <summary>Asks for a file and saves the script in it. The window for the file comes first, because writing the script can take long and the user may go on meanwhile.</summary>
    /// <returns>Completion of the file.</returns>
    private async Task SaveAsync()
    {
        var target = _target;
        var name = $"{target.Scope?.Name ?? Path.GetFileNameWithoutExtension(target.Session.Name)}-changes.sql";
        if (await _shell.Files.SaveAsync("Save script", name, ("SQL script", ".sql")) is not { } path || !IsTarget(target) || await WriteAsync() is not { } script)
        {
            return;
        }

        var text = Script(script.Comparison, script.Steps);
        var (succeeded, _) = await _shell.Work.RunAsync($"Saving {Path.GetFileName(path)}", async token =>
        {
            await TextFile.WriteAsync(path, writer => writer.WriteAsync(text), token).ConfigureAwait(false);
            return true;
        });
        if (succeeded)
        {
            _shell.Work.Report($"Saved {Path.GetFileName(path)}.");
        }
    }

    /// <summary>Opens the script in the editor.</summary>
    /// <param name="open">Opens a script.</param>
    /// <returns>Completion of the script.</returns>
    private async Task OpenAsync(Action<IDataSession, string, string?> open)
    {
        if (await WriteAsync() is not { } script || _isClosed)
        {
            return;
        }

        var target = script.Comparison.Target;
        open(target.Session, Script(script.Comparison, script.Steps), $"Changes of {target.Title}");
    }
}
