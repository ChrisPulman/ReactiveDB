// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Name and SQL from which a new operation starts.</summary>
/// <param name="Name">Name of a table or query.</param>
/// <param name="Sql">SQL.</param>
internal sealed record OperationStart(string Name, string Sql)
{
    /// <summary>Reads the SQL of a page.</summary>
    /// <param name="page">Page, or null.</param>
    /// <returns>Its SQL, or null when it has none.</returns>
    internal static OperationStart? Of(IPage? page) => page switch
    {
        QueryPage { Statement: { } sql } query when !string.IsNullOrWhiteSpace(sql) => new(query.Item?.Name ?? "query", sql),
        IRowsOwner { Offer: { } offer } => new(offer.Name, offer.Sql),
        _ => null,
    };
}
