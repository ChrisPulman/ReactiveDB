// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>What a task does with the chosen values.</summary>
/// <param name="Meaning">Description in one sentence.</param>
/// <param name="Sql">Query that shows the answer, or the rows before and after a change.</param>
internal sealed record GuideScript(string Meaning, string Sql)
{
    /// <summary>Gets the sort keys of the query. They are separate, because views of SQL Server cannot have them.</summary>
    internal string Order { get; init; } = string.Empty;

    /// <summary>Gets a statement that has to run before the query, or an empty string. It changes no data.</summary>
    internal string Setup { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the query can be stored as a view.</summary>
    internal bool CanBeView { get; init; } = true;

    /// <summary>Gets the change of a task that writes, or null.</summary>
    internal GuideChange? Change { get; init; }

    /// <summary>Gets what is missing before the query can run, or null.</summary>
    internal GuideRepair? Repair { get; init; }

    /// <summary>Gets the tables that are read, so that a task on huge tables waits until it is started.</summary>
    internal IReadOnlyList<TableModel> Reads { get; init; } = [];

    /// <summary>Gets the complete query.</summary>
    internal string Query => Order.Length == 0 ? Sql : $"{Sql}\n{Order}";

    /// <summary>Gets the SQL that is shown and that continues in an editor.</summary>
    internal string Text => $"{(Setup.Length == 0 ? string.Empty : $"{Setup};\n")}{Change?.Sql ?? $"{Query};"}";

    /// <summary>Writes the query of a view.</summary>
    /// <param name="flavor">Language of the source.</param>
    /// <returns>The query, without an order where views cannot have one.</returns>
    internal string View(SqlFlavor flavor) => flavor is SqlFlavor.SqlServer ? Sql : Query;
}
