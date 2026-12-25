// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Runs schema changes for dialogs and brings the open pages up to date.</summary>
internal static class DesignChange
{
    /// <summary>Runs steps on a worker thread. A failure says what is left of the change.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="steps">Ordered steps.</param>
    /// <param name="run">Runs the steps, or null for the usual way.</param>
    /// <param name="progress">Receives the step that runs.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    /// <exception cref="InputException">A step failed.</exception>
    internal static async Task RunAsync(
        AppShell shell,
        IDataSession session,
        IReadOnlyList<DesignStep> steps,
        Func<IReadOnlyList<DesignStep>, IProgress<WorkProgress>, CancellationToken, Task>? run,
        IProgress<WorkProgress> progress,
        CancellationToken cancellationToken)
    {
        if (shell.Work.Reserved(session) is { } running)
        {
            throw new InputException($"Wait until this finishes, or cancel it: {running.Text}.");
        }

        try
        {
            await Task.Run(() => run?.Invoke(steps, progress, cancellationToken) ?? DesignRun.RunAsync(session, steps, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            var reason = cancellationToken.IsCancellationRequested ? "Canceled" : ErrorText.For(error).TrimEnd('.');
            var rest = IsUndone(session, steps)
                ? "Nothing was changed."
                : "Steps that already ran stay in place, because this source cannot undo them. Close this dialog and review the changes again.";
            throw new InputException($"{reason}. {rest}", error);
        }
    }

    /// <summary>Reports whether a failed script leaves nothing behind.</summary>
    /// <param name="session">Source.</param>
    /// <param name="steps">Steps.</param>
    /// <returns>Whether the source undoes every step.</returns>
    internal static bool IsUndone(IDataSession session, IReadOnlyList<DesignStep> steps) => steps.Count == 1
        || ((session.Dialect.Features & DialectFeatures.TransactionalDesign) != 0 && DesignEdits.IndexOf(steps, static step => step.OutsideTransaction) < 0);

    /// <summary>Asks about unsaved changes on the pages of a table before its structure changes.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="keep">Section that makes the change, or null.</param>
    /// <returns>Whether the change can continue.</returns>
    internal static async Task<bool> CanChangeAsync(AppShell shell, IDataSession session, CatalogItem item, ISection? keep = null)
    {
        foreach (var page in Pages(shell, session, item))
        {
            if (page.Title.Value.IsChanged && !(page is SectionPage sections ? await sections.CanReopenAsync(keep) : await page.CanCloseAsync()))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Brings the explorer and the open pages up to date after a change.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="before">Changed entry, or null for a new one.</param>
    /// <param name="after">Entry with its new name, or null when it was removed.</param>
    /// <param name="keep">Section that made the change, or null.</param>
    /// <returns>Completion of the refresh.</returns>
    internal static async Task ShowAsync(AppShell shell, IDataSession session, CatalogItem? before, CatalogItem? after, ISection? keep = null)
    {
        await shell.RefreshAsync(session);
        if (before is not null)
        {
            await FollowAsync(shell, session, before, after, keep);
        }
    }

    /// <summary>Shows a change that affected many entries. Pages of tables that no longer exist close.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the refresh.</returns>
    internal static async Task ShowAllAsync(AppShell shell, IDataSession session)
    {
        await shell.RefreshAsync(session);
        foreach (var page in (IPage[])[.. shell.Pages.Items])
        {
            if (page is not SectionPage { Item: { } item } sections || !ReferenceEquals(page.Session, session))
            {
                continue;
            }

            var (_, exists) = await shell.Work.RunAsync($"Checking {item.Name}", token => ExistsAsync(session, item, token));
            if (exists)
            {
                await sections.ReopenAsync(null);
            }
            else
            {
                _ = await shell.Pages.CloseAsync(page);
            }
        }
    }

    /// <summary>Brings the open pages of an entry up to date.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="before">Entry before the change.</param>
    /// <param name="after">Entry after the change, or null when it was removed.</param>
    /// <param name="keep">Section that shows the change already, or null.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task FollowAsync(AppShell shell, IDataSession session, CatalogItem before, CatalogItem? after, ISection? keep = null)
    {
        foreach (var page in Pages(shell, session, before))
        {
            if (after is null || !DesignCatalog.IsSame(before, after))
            {
                await ReplaceAsync(shell, page, after switch
                {
                    { Kind: CatalogKind.Schema } => page.Item! with { Schema = after.Name },
                    { } table when page.Item is { Owner: not null } part && table.IsRelation => part with { Owner = table.Name },
                    _ => after,
                });
            }
            else if (page is SectionPage sections)
            {
                await sections.ReopenAsync(keep);
            }
            else if (page is ObjectPage details)
            {
                await details.LoadAsync();
            }
        }
    }

    /// <summary>Closes the page of an entry that was renamed or removed. The active page of a renamed entry opens again with its new name.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="page">Page.</param>
    /// <param name="after">Entry with its new name, or null when it was removed.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ReplaceAsync(AppShell shell, IPage page, CatalogItem? after)
    {
        var section = (page as SectionPage)?.CurrentId;
        var isActive = ReferenceEquals(shell.Pages.Current, page);
        if (!await shell.Pages.CloseAsync(page) || !isActive || after is null || page.Session is not { } session)
        {
            return;
        }

        if (after.IsRelation)
        {
            _ = shell.OpenTable(session, after, section);
        }
        else
        {
            await shell.OpenAsync(session, after);
        }
    }

    /// <summary>Reports whether a table still exists.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Whether it does.</returns>
    private static async Task<bool> ExistsAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var parent = DesignCatalog.Scope(item);
        await foreach (var other in session.Catalog!.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (DesignCatalog.IsSame(other, item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the pages of an entry and of everything inside it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>The pages.</returns>
    private static List<IPage> Pages(AppShell shell, IDataSession session, CatalogItem item)
    {
        var found = new List<IPage>();
        foreach (var page in shell.Pages.Items)
        {
            if (ReferenceEquals(page.Session, session) && page.Item is { } shown && (IsInside(shown, item) || DesignCatalog.IsSame(shown, item)))
            {
                found.Add(page);
            }
        }

        return found;
    }

    /// <summary>Reports whether an entry belongs to a schema or table.</summary>
    /// <param name="inner">Entry.</param>
    /// <param name="outer">Schema or table.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsInside(CatalogItem inner, CatalogItem outer) => inner.Database == outer.Database && (outer.Kind is CatalogKind.Schema
        ? inner.Schema == outer.Name
        : outer.IsRelation && inner.Owner == outer.Name && inner.Schema == outer.Schema);
}
