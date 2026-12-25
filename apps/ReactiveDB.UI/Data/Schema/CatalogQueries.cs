// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The catalog queries of a server for one scope. Every query returns normalized column names, so that one reader suits all servers.</summary>
/// <remarks>Queries use the markers <c>@schema</c>, <c>@name</c> and <c>@column</c> of the scope, and <c>@owner</c>, <c>@text</c> and <c>@limit</c> in searches.</remarks>
internal sealed record CatalogQueries
{
    /// <summary>Gets the query for other databases of the server, or null when they cannot be read. Column <c>name</c>.</summary>
    internal string? Databases { get; init; }

    /// <summary>Gets the query for schemas. Column <c>name</c>.</summary>
    internal required string Schemas { get; init; }

    /// <summary>Gets the query for tables and views without sizes. Columns <c>schema_name, table_name, type, estimated_rows</c>.</summary>
    internal required string Relations { get; init; }

    /// <summary>Gets the query for the numbers of <c>sequences</c> and <c>routines</c>.</summary>
    internal required string Counts { get; init; }

    /// <summary>Gets the query for sizes, comments and definitions. See <see cref="DraftRows.AddTable"/>.</summary>
    internal required string Tables { get; init; }

    /// <summary>Gets the query for view statements, or null when <see cref="Tables"/> has them. Column <c>definition</c>.</summary>
    internal string? Views { get; init; }

    /// <summary>Gets the query for columns in order. See <see cref="DraftRows.AddColumn"/>.</summary>
    internal required string Columns { get; init; }

    /// <summary>Gets the query for key columns, or null when <see cref="Indexes"/> has them. See <see cref="DraftRows.AddKey(TableDraft, IReadOnlyDictionary{string, object?})"/>.</summary>
    internal string? Keys { get; init; }

    /// <summary>Gets the query for foreign key columns. See <see cref="DraftRows.AddReference"/>.</summary>
    internal required string ForeignKeys { get; init; }

    /// <summary>Gets the query for the tables that refer to others. Columns <c>schema_name, table_name, ref_schema, ref_table</c>.</summary>
    internal required string References { get; init; }

    /// <summary>Gets the query for foreign key actions, or null when <see cref="ForeignKeys"/> has them.</summary>
    internal string? Actions { get; init; }

    /// <summary>Gets the query for row conditions, or null when the server has none. See <see cref="DraftRows.AddCheck"/>.</summary>
    internal string? Checks { get; init; }

    /// <summary>Gets the query for index parts. See <see cref="DraftRows.AddIndex"/>.</summary>
    internal required string Indexes { get; init; }

    /// <summary>Gets the query for triggers. See <see cref="DraftRows.AddTrigger"/>.</summary>
    internal required string Triggers { get; init; }

    /// <summary>Gets the query for sequences and their settings.</summary>
    internal required string Sequences { get; init; }

    /// <summary>Gets the query for the settings of one sequence when the list does not have them, or null.</summary>
    internal string? Sequence { get; init; }

    /// <summary>Gets the query for functions and procedures.</summary>
    internal required string Routines { get; init; }

    /// <summary>Gets the query for the parameters of one routine.</summary>
    internal required string Parameters { get; init; }

    /// <summary>Gets the function that finds the default values of parameters in the text of a routine, or null when the query returns them.</summary>
    internal Func<List<ParameterModel>, string, List<ParameterModel>>? Defaults { get; init; }

    /// <summary>Gets the query that finds tables and views.</summary>
    internal required string FindRelations { get; init; }

    /// <summary>Gets the query that finds columns.</summary>
    internal required string FindColumns { get; init; }

    /// <summary>Gets the query for entries that refer to a table, view, sequence or column. It returns the text of entries whose columns are not known.</summary>
    internal required string Dependents { get; init; }

    /// <summary>Gets the statement that returns the original definition of an entry, or null when the queries have it.</summary>
    internal Func<CatalogItem, string?>? Original { get; init; }
}
