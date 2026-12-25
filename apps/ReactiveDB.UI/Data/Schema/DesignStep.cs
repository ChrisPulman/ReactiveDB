// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One statement of a schema change.</summary>
/// <param name="Sql">Statement without a trailing semicolon.</param>
/// <param name="Summary">Plain description, such as "Add column city".</param>
/// <param name="RewritesRows">Whether the source copies or scans every row, so that large tables take time.</param>
/// <param name="LosesData">Whether stored values can be lost.</param>
internal sealed record DesignStep(string Sql, string Summary, bool RewritesRows = false, bool LosesData = false)
{
    /// <summary>Gets a value indicating whether the source rejects or ignores the statement inside a transaction.</summary>
    internal bool OutsideTransaction { get; init; }

    /// <summary>Gets the stored table that this step sets aside because a new copy replaces it, or null.</summary>
    internal CatalogItem? Replaces { get; init; }
}
