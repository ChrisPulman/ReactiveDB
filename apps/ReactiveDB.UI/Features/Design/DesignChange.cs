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

    /// <summary>Asks about unsaved changes on every page of a table before many tables change.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Whether the change can continue.</returns>
    internal static async Task<bool> CanChangeAllAsync(AppShell shell, IDataSession session)
    {
        foreach (var page in TablePages(shell, session))
        {
            if (page.Title.Value.IsChanged && !await page.CanReopenAsync(null))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Brings the explorer and the open pages up to date after a change. The pages start again at once, so that nothing is lost that is entered while the explorer is read.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="before">Changed entry, or null for a new one.</param>
    /// <param name="after">Entry with its new name, or null when it was removed.</param>
    /// <param name="part">Part of the entry before and after it got another name, or null.</param>
    /// <returns>Completion of the refresh.</returns>
    internal static async Task ShowAsync(AppShell shell, IDataSession session, CatalogItem? before, CatalogItem? after, (CatalogItem Before, CatalogItem After)? part = null)
    {
        if ((part?.Before ?? before) is { } old && (part?.After ?? after) is { } renamed && !DesignCatalog.IsSame(old, renamed))
        {
            shell.Explorer.Rename(session, old, renamed);
        }

        // The pages of the part come first, because the entry would read them again with the old name.
        var followingPart = part is { } names ? FollowAsync(shell, session, names.Before, names.After) : Task.CompletedTask;
        var following = before is null ? Task.CompletedTask : FollowAsync(shell, session, before, after);
        await shell.RefreshAsync(session);
        await following;
        await followingPart;
    }

    /// <summary>Shows a change that affected many entries. The pages start again at once, and those of tables that no longer exist close.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the refresh.</returns>
    internal static async Task ShowAllAsync(AppShell shell, IDataSession session)
    {
        var pages = TablePages(shell, session);
        var following = Task.WhenAll(pages.ConvertAll(static page => page.ReopenAsync(null)));
        await shell.RefreshAsync(session);
        await following;
        foreach (var page in pages)
        {
            var item = page.Item!;
            var (succeeded, exists) = await shell.Work.RunAsync($"Checking {item.Name}", token => ExistsAsync(session, item, token));
            if (succeeded && !exists)
            {
                _ = await shell.Pages.CloseAsync(page);
            }
        }
    }

    /// <summary>Brings the open pages of an entry up to date. Every page starts again or closes before anything is awaited.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="before">Entry before the change.</param>
    /// <param name="after">Entry after the change, or null when it was removed.</param>
    /// <param name="keep">Section that shows the change already, or null.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task FollowAsync(AppShell shell, IDataSession session, CatalogItem before, CatalogItem? after, ISection? keep = null)
    {
        var pages = Pages(shell, session, before);
        if (after is not null && DesignCatalog.IsSame(before, after))
        {
            await Task.WhenAll(pages.ConvertAll(page => page switch
            {
                SectionPage sections => sections.ReopenAsync(keep),
                ObjectPage details => details.LoadAsync(),
                _ => Task.CompletedTask,
            }));
            return;
        }

        await ReplaceAsync(shell, session, pages, after);
    }

    /// <summary>Closes the pages of an entry that was renamed or removed. The active page of a renamed entry opens again with its new name.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="pages">Pages of the entry and of everything inside it.</param>
    /// <param name="after">Entry with its new name, or null when it was removed.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ReplaceAsync(AppShell shell, IDataSession session, List<IPage> pages, CatalogItem? after)
    {
        var active = pages.Find(page => ReferenceEquals(page, shell.Pages.Current));
        var section = (active as SectionPage)?.CurrentId;

        // The question about unsaved work came before the change. Now this work could not be stored any more.
        await shell.Pages.RemoveAllAsync(pages);
        if (active is null || after is null)
        {
            return;
        }

        var shown = after switch
        {
            { Kind: CatalogKind.Schema } => active.Subject! with { Schema = after.Name },
            { IsRelation: true } when active.Subject is { Owner: not null } part => part with { Owner = after.Name },
            _ => after,
        };
        if (shown.IsRelation)
        {
            _ = shell.OpenTable(session, shown, section);
        }
        else
        {
            await shell.OpenAsync(session, shown);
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

    /// <summary>Finds the pages of tables and views.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>The pages.</returns>
    private static List<SectionPage> TablePages(AppShell shell, IDataSession session)
    {
        var found = new List<SectionPage>();
        foreach (var page in shell.Pages.Items)
        {
            if (page is SectionPage { Item: not null } sections && ReferenceEquals(page.Session, session))
            {
                found.Add(sections);
            }
        }

        return found;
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
            if (ReferenceEquals(page.Session, session) && page.Subject is { } shown && (IsInside(shown, item) || DesignCatalog.IsSame(shown, item)))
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
