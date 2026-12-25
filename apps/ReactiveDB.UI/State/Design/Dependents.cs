// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds and describes the entries that use another entry.</summary>
internal static class Dependents
{
    /// <summary>Most views that are followed to the views that use them.</summary>
    private const int MostFollowed = 200;

    /// <summary>Finds the entries that use an entry directly.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The entries, or null when the source cannot tell.</returns>
    internal static async Task<IReadOnlyList<DependentModel>?> FindAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        // The catalogs answer for the owner of a key, index or trigger, and those are only parts of a table.
        var isKnown = item.Kind is CatalogKind.Table or CatalogKind.View or CatalogKind.Column or CatalogKind.Sequence or CatalogKind.Routine;
        return isKnown && session.Catalog is { } catalog ? await catalog.DependentsAsync(item, cancellationToken).ConfigureAwait(false) : [];
    }

    /// <summary>Lists views together with all views that use them. A view comes after the views that use it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="first">Entries that use the removed one.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The views in the order in which they can be deleted.</returns>
    internal static async Task<IReadOnlyList<CatalogItem>> ViewsAsync(IDataSession session, IReadOnlyList<DependentModel> first, CancellationToken cancellationToken)
    {
        var order = new List<CatalogItem>();
        foreach (var dependent in first)
        {
            await FollowAsync(dependent).ConfigureAwait(false);
        }

        order.Reverse();
        return order;

        async Task FollowAsync(DependentModel dependent)
        {
            if (dependent.Kind is not DependencyKind.View || order.Count >= MostFollowed)
            {
                return;
            }

            // A view that is reached again moves behind its latest user.
            _ = order.RemoveAll(view => DesignCatalog.IsSame(view, dependent.Item));
            order.Add(dependent.Item);
            foreach (var next in await FindAsync(session, dependent.Item, cancellationToken).ConfigureAwait(false) ?? [])
            {
                await FollowAsync(next).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Describes entries in one sentence.</summary>
    /// <param name="dependents">Entries.</param>
    /// <returns>Names with their kinds.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string List(IReadOnlyList<DependentModel> dependents) => Counts.List(SqlList.Map(dependents, Describe));

    /// <summary>Describes an entry.</summary>
    /// <param name="dependent">Entry.</param>
    /// <returns>Its name and kind.</returns>
    private static string Describe(DependentModel dependent) => dependent.Kind switch
    {
        DependencyKind.ForeignKey => $"{dependent.Item.Name} (reference{(dependent.Item.Kind is CatalogKind.Table && dependent.Detail is { } columns ? $" from {columns}" : null)})",
        DependencyKind.Default => $"{dependent.Item.Owner}.{dependent.Item.Name} (default value)",
        DependencyKind.Inheritance => $"{dependent.Item.Name} (part of the table)",
        DependencyKind.Routine => $"{dependent.Item.Name} (function)",
        _ => $"{dependent.Item.Name} ({dependent.Kind.ToString().ToLowerInvariant()})",
    };
}
