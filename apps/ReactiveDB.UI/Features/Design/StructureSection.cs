// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Shows and changes the structure of a table.</summary>
internal sealed class StructureSection : ISection
{
    /// <summary>The page.</summary>
    private readonly SectionContext _context;

    /// <summary>The table.</summary>
    private readonly CatalogItem _item;

    /// <summary>Reads the structure.</summary>
    private readonly LoadPanel<TableModel> _panel;

    /// <summary>The latest review.</summary>
    private readonly SingleWork _review;

    /// <summary>Designer, or null until the structure was read.</summary>
    private TableDesigner? _designer;

    /// <summary>Whether another review was requested while the previous one still brings the pages up to date.</summary>
    private bool _isRequested;

    /// <summary>Whether the window with the steps was shown in the present review.</summary>
    private bool _wasShown;

    /// <summary>Whether the section was closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="StructureSection"/> class.</summary>
    /// <param name="context">Page.</param>
    /// <param name="item">Table.</param>
    private StructureSection(SectionContext context, CatalogItem item)
    {
        _context = context;
        _item = item;
        _review = new(Shell.Steps);
        _panel = new("Reading the structure…", (_, token) => Session.DescribeAsync(_item, token).AsTask(), ShowTable, Shell.Work.Report);
    }

    /// <inheritdoc/>
    public Control View => _panel.View;

    /// <inheritdoc/>
    public bool IsChanged => _designer?.Design.IsChanged is true;

    /// <summary>Gets the application.</summary>
    private AppShell Shell => _context.Shell;

    /// <summary>Gets the source.</summary>
    private IDataSession Session => _context.Session;

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _isClosed = true;
        return _panel.DisposeAsync();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _panel.Focus(() => _designer!.FocusStart());

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        if (isVisible && !IsChanged)
        {
            _ = _panel.LoadAsync();
        }
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Key.F5 || modifiers != KeyModifiers.None || IsChanged)
        {
            return _designer?.HandleKey(key, modifiers) is true;
        }

        _ = _panel.LoadAsync();
        return true;
    }

    /// <inheritdoc/>
    public async ValueTask<bool> CanCloseAsync()
    {
        if (!await Shell.Dialogs.ConfirmAsync($"Discard the changes to {_item.Name}?", "The structure was changed here but not stored yet.", "Discard changes", true))
        {
            return false;
        }

        _designer?.Design.Discard();
        return true;
    }

    /// <summary>Creates the section.</summary>
    /// <param name="context">Page.</param>
    /// <returns>The section.</returns>
    internal static StructureSection Create(SectionContext context) => new(context, context.Item!);

    /// <summary>Compares two definitions of the same table.</summary>
    /// <param name="left">First definition.</param>
    /// <param name="right">Second definition.</param>
    /// <returns>Whether nothing important differs.</returns>
    private static bool IsSame(TableModel left, TableModel right) => left.Definition is not null && left.Definition == right.Definition && left.Columns.Count == right.Columns.Count;

    /// <summary>Takes over a newer reading of the stored table. Changes that are not stored stay.</summary>
    /// <param name="designer">Designer.</param>
    /// <param name="table">Definition in the source.</param>
    /// <returns>Completion when the designer shows it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task TakeAsync(TableDesigner designer, TableModel table) => designer.RenewAsync(design =>
    {
        if (design.IsChanged)
        {
            design.Rebase(table);
        }
        else
        {
            design.Load(table);
        }
    });

    /// <summary>Shows a stored definition. Changes that were made in the meantime stay.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The designer.</returns>
    private TableDesigner ShowTable(TableModel table)
    {
        if (_designer is { } current)
        {
            _ = current.RenewAsync(design =>
            {
                if (!design.IsChanged && (design.Stored is not { } stored || !IsSame(stored, table)))
                {
                    design.Load(table);
                }
            });
            return current;
        }

        var reason = table.Item.Kind is CatalogKind.View
            ? "A view gets its columns from its query. Change the query under Definition."
            : DesignAccess.Reason(Session, table.Item);
        var designer = TableDesigner.Create(new(Session.Dialect, table, table), new(EditAsync, OpenTable, ReviewAsync, "Review changes…") { Reason = reason });
        designer.Design.Changed += _context.Update;
        _designer = designer;
        return designer;
    }

    /// <summary>Opens another table.</summary>
    /// <param name="item">Table.</param>
    private void OpenTable(CatalogItem item) => _ = Shell.OpenTable(Session, item, SectionIds.Structure);

    /// <summary>Asks for the details of a part.</summary>
    /// <param name="line">Place of the part.</param>
    /// <returns>Place of the part after the dialog.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task<DesignLine?> EditAsync(DesignLine line) => DesignDialogs.EditAsync(Shell, Session, _designer!.Design, line);

    /// <summary>
    /// Shows the statements of the changes and runs them. One review is open at a time.
    /// A request that comes after the window with the steps closed is about later changes, so it waits until the pages are up to date.
    /// </summary>
    /// <returns>Completion of the review.</returns>
    private Task ReviewAsync()
    {
        if (_designer is not { } designer)
        {
            return Task.CompletedTask;
        }

        _isRequested |= _review.IsRunning && _wasShown;
        return _review.RunAsync(() => TryReviewAsync(designer));
    }

    /// <summary>Shows the statements of the changes and runs them, or shows why that failed.</summary>
    /// <param name="designer">Designer.</param>
    /// <returns>Completion of the review.</returns>
    private async Task TryReviewAsync(TableDesigner designer)
    {
        do
        {
            _isRequested = false;
            _wasShown = false;
            try
            {
                await CheckAndRunAsync(designer);
            }
            catch (Exception error)
            {
                designer.Fail(ErrorText.For(error));
            }
        }
        while (_isRequested && designer.Design.IsChanged && !_isClosed);
    }

    /// <summary>Shows the statements of the changes and runs them.</summary>
    /// <param name="designer">Designer.</param>
    /// <returns>Completion of the review.</returns>
    private async Task CheckAndRunAsync(TableDesigner designer)
    {
        var design = designer.Design;
        designer.Fail(null);
        if (await ReadAsync() is not { } stored)
        {
            return;
        }

        var isKnown = IsSame(design.Stored!, stored);
        if (isKnown)
        {
            design.Refresh(stored);
        }
        else
        {
            await TakeAsync(designer, stored);
        }

        var isOutdated = true;
        while (isOutdated && await PlanAsync(designer, stored) is var (requested, plan))
        {
            var canChange = true;
            var isDone = await DesignReview.ShowAsync(Shell, Request(plan, plan.Stored ?? stored, isKnown) with
            {
                Question = async () =>
                {
                    canChange = !ReferenceEquals(design.Current, requested) || (await DesignChange.CanChangeAsync(Shell, Session, _item, this) && !_isClosed);
                    return _wasShown = canChange && ReferenceEquals(design.Current, requested);
                },
            });
            if (_wasShown)
            {
                await FinishAsync(designer, requested, isDone);
                return;
            }

            // The steps of a design that changed before the window opened are written again.
            isOutdated = canChange && !ReferenceEquals(design.Current, requested);
        }
    }

    /// <summary>Writes the steps of the changes. Changes that are made while the source is asked are part of them too.</summary>
    /// <param name="designer">Designer.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The requested table and its steps, or null when there is nothing to show.</returns>
    private async Task<(TableModel Requested, DesignPlan Plan)?> PlanAsync(TableDesigner designer, TableModel stored)
    {
        var design = designer.Design;
        while (true)
        {
            var requested = design.Current;
            var (_, plan) = await Shell.Work.RunAsync($"Checking {_item.Name}", token => DesignPlan.CreateAsync(Session, stored, requested, token));
            if (plan is null || _isClosed || !design.IsChanged)
            {
                return null;
            }

            if (!ReferenceEquals(design.Current, requested))
            {
                continue;
            }

            if (plan.Problem is not null)
            {
                designer.Fail(plan.Problem);
                return null;
            }

            if (plan.Steps.Count != 0)
            {
                return (requested, plan);
            }

            designer.Renew(() => design.Load(stored));
            Shell.Work.Report($"{_item.Name} already has this structure.");
            return null;
        }
    }

    /// <summary>Describes the review.</summary>
    /// <param name="plan">Statements.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="isKnown">Whether the stored table is still the one that was shown.</param>
    /// <returns>The description.</returns>
    private ReviewRequest Request(DesignPlan plan, TableModel stored, bool isKnown)
    {
        var losesData = DesignReview.LosesData(plan.Steps) && stored.Rows != 0;
        var rows = losesData ? $"{_item.Name} has {Counts.Rows(stored)}. Some steps delete data for good." : string.Empty;
        var changed = isKnown ? string.Empty : "The table was changed somewhere else in the meantime. Your changes were kept. ";
        return new(Session, $"Change {_item.Name}?", "Run these changes", plan.Steps)
            { Text = $"{changed}{rows}".TrimEnd(), Warning = plan.Warning, TypeToConfirm = losesData ? _item.Name : null };
    }

    /// <summary>Reads the structure again after a review. Changes that did not succeed or that are made in the meantime stay in the design.</summary>
    /// <param name="designer">Designer.</param>
    /// <param name="requested">Table that the steps create.</param>
    /// <param name="done">Whether every step succeeded.</param>
    /// <returns>Completion of the work.</returns>
    private async Task FinishAsync(TableDesigner designer, TableModel requested, bool done)
    {
        var design = designer.Design;
        var following = Task.CompletedTask;
        if (done)
        {
            // The steps succeeded, even when the structure cannot be read at the moment, for example after a lost connection.
            var ran = DesignEdits.WithoutBlanks(requested);
            designer.Renew(() => design.Load(ran with { Columns = SqlList.Map(ran.Columns, static column => column with { Original = column.Name }) }));
            following = DesignChange.FollowAsync(Shell, Session, _item, _item, this);
        }

        if (await ReadAsync() is { } table && (done || !IsSame(design.Stored!, table)))
        {
            await TakeAsync(designer, table);
        }

        if (!done)
        {
            return;
        }

        await following;
        await Shell.RefreshAsync(Session);
        Shell.Work.Report($"Changed {_item.Name}.");
    }

    /// <summary>Reads the stored structure.</summary>
    /// <returns>The structure, or null when it cannot be read or the section was closed.</returns>
    private async Task<TableModel?> ReadAsync()
    {
        var (_, table) = await Shell.Work.RunAsync($"Reading {_item.Name}", token => Session.DescribeAsync(_item, token).AsTask());
        return _isClosed ? null : table;
    }
}
