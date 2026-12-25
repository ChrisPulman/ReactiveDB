// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Adds and removes entries of a file source and shows the result.</summary>
internal static class FileEntries
{
    /// <summary>Gets the relation of a command target.</summary>
    /// <param name="target">Target.</param>
    /// <returns>The relation, or null when the target is something else.</returns>
    internal static FileRelation? Relation(CommandTarget target) => target is { Session: FileSession session, Relation: { } item } ? session.Find(item) : null;

    /// <summary>Adds an entry, lists the source again and opens the entry.</summary>
    /// <param name="target">Source.</param>
    /// <param name="relation">Entry.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task OpenAsync(CommandTarget target, FileRelation relation)
    {
        var item = await AddAsync(target, relation);
        _ = target.Shell.OpenTable(target.Source, item);
    }

    /// <summary>Adds an entry and lists the source again.</summary>
    /// <param name="target">Source.</param>
    /// <param name="relation">Entry.</param>
    /// <returns>The entry in the list.</returns>
    internal static async Task<CatalogItem> AddAsync(CommandTarget target, FileRelation relation)
    {
        var session = (FileSession)target.Source;
        var item = Existing(session, relation) ?? session.Add(relation);
        await target.Shell.RefreshAsync(session);
        target.Shell.Work.Report($"Added {item.Name} to {session.Name}. It stays until you close the source.");
        return item;
    }

    /// <summary>Removes an added entry, its pages and its line in the list.</summary>
    /// <param name="target">Entry.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task RemoveAsync(CommandTarget target)
    {
        var item = target.Relation!;
        var pages = new List<IPage>();
        foreach (var page in target.Shell.Pages.Items)
        {
            if (ReferenceEquals(page.Session, target.Source) && page.Item?.Name == item.Name)
            {
                pages.Add(page);
            }
        }

        if (!await target.Shell.Pages.CloseAsync(pages))
        {
            return;
        }

        ((FileSession)target.Source).Remove(item);
        await target.Shell.RefreshAsync(target.Source);
        target.Shell.Work.Report($"Removed {item.Name} from the explorer. The files are unchanged.");
    }

    /// <summary>Lists the source again and starts the page of an entry again, because its columns can be different now.</summary>
    /// <param name="target">Entry that is read in another way.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task RestartAsync(CommandTarget target)
    {
        await target.Shell.RefreshAsync(target.Source);
        var pages = target.Shell.Pages;
        if (Relation(target) is not { Item: var item } || PageOf(target, item) is not { } page)
        {
            return;
        }

        var position = Position(pages.Items, page);
        var isFront = ReferenceEquals(pages.Current, page);
        var hasKeyboard = FocusFinder.IsWithin(page.View) || FocusFinder.Current(page.View) is null;
        var section = page.Current is DetailsSection ? FilesFeature.Details : null;
        if (!await pages.CloseAsync(page) || target.Shell.OpenTable(target.Source, item, section, false) is not { } opened)
        {
            return;
        }

        pages.Move(opened, position);
        if (isFront)
        {
            pages.Activate(opened, hasKeyboard);
        }
    }

    /// <summary>Finds the page with the rows of an entry.</summary>
    /// <param name="target">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>The page, or null.</returns>
    private static SectionPage? PageOf(CommandTarget target, CatalogItem item)
    {
        foreach (var page in target.Shell.Pages.Items)
        {
            if (page is SectionPage found && ReferenceEquals(found.Session, target.Source) && found.Item?.Name == item.Name)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Finds the position of an open page.</summary>
    /// <param name="pages">Pages.</param>
    /// <param name="page">Page.</param>
    /// <returns>The position.</returns>
    private static int Position(IReadOnlyList<IPage> pages, IPage page)
    {
        var index = 0;
        while (index < pages.Count && !ReferenceEquals(pages[index], page))
        {
            index++;
        }

        return index;
    }

    /// <summary>Finds an entry that shows the same state of a lake table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="relation">New entry.</param>
    /// <returns>The entry in the list, or null.</returns>
    private static CatalogItem? Existing(FileSession session, FileRelation relation) =>
        relation.Origin.IsLake && session.Find(relation.Item) is { } found && found.Origin.Path == relation.Origin.Path && found.Origin.Point == relation.Origin.Point ? found.Item : null;
}
