// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>One change to a stored table that every source must carry out.</summary>
/// <param name="Name">Short name for failures.</param>
/// <param name="Table">Table that changes.</param>
/// <param name="Change">Edits the stored definition the way a designer does.</param>
/// <param name="Needs">Features without which the change does not exist.</param>
internal sealed record DialectCase(string Name, string Table, Func<TableModel, DialectSource, TableModel> Change, DialectFeatures Needs = DialectFeatures.None)
{
    /// <summary>Gets the columns whose values must survive under their new names.</summary>
    internal string Keeps { get; init; } = "code";

    /// <inheritdoc/>
    public override string ToString() => Name;
}
