// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>A named query or command that a database offers to other computers.</summary>
/// <param name="Name">Name with letters, digits, periods, underscores and hyphens.</param>
/// <param name="Sql">Fixed SQL. Clients never see or send SQL.</param>
/// <param name="IsCommand">Whether it changes the database instead of returning rows.</param>
/// <param name="Description">Explanation for the people who use it.</param>
internal sealed record SharedOperation(string Name, string Sql, bool IsCommand, string Description = "")
{
    /// <summary>Rows of one answer unless the owner chooses another limit.</summary>
    internal const int DefaultRows = 1000;

    /// <summary>Largest limit. The size of an answer usually ends it earlier.</summary>
    internal const int MaximumRows = 100_000;

    /// <summary>Seconds for one execution unless the owner chooses another limit.</summary>
    internal const int DefaultSeconds = 30;

    /// <summary>Longest time limit in seconds.</summary>
    internal const int MaximumSeconds = 3600;

    /// <summary>Gets a value indicating whether clients can run it now.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Gets the largest number of rows in one answer.</summary>
    public int Rows { get; init; } = DefaultRows;

    /// <summary>Gets the seconds after which an execution is stopped.</summary>
    public int Seconds { get; init; } = DefaultSeconds;

    /// <summary>Gets the names and SQL types of the returned columns, which let a client restore dates and other values that JSON writes as text.</summary>
    public IReadOnlyList<SharedColumn> Columns { get; init; } = [];
}
