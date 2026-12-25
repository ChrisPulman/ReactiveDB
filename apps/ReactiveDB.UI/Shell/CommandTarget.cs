// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Shell;

/// <summary>What a command acts on.</summary>
/// <param name="Shell">Application.</param>
/// <param name="Session">Data source, or null when none is selected.</param>
/// <param name="Item">Catalog entry, or null for the source itself.</param>
/// <param name="Page">Active page, or the page whose menu was opened.</param>
internal sealed record CommandTarget(AppShell Shell, IDataSession? Session = null, CatalogItem? Item = null, IPage? Page = null)
{
    /// <summary>Gets the source of a command that needs one. The command list makes sure that it exists.</summary>
    internal IDataSession Source => Session ?? throw new InvalidOperationException("Open a database or data file first.");

    /// <summary>Gets the selected table or view, or null.</summary>
    internal CatalogItem? Relation => Item is { IsRelation: true } ? Item : null;

    /// <summary>Gets the rows of the active page, or null when it has none.</summary>
    internal RowsOffer? Offer => (Page as IRowsOwner)?.Offer;

    /// <summary>Gets the name shown beside the command, or an empty string.</summary>
    internal string Name => Item?.Name ?? Session?.Name ?? string.Empty;
}
