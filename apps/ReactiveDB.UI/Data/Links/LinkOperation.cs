// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Links;

/// <summary>A named operation that a server offers.</summary>
/// <param name="Name">Registered name.</param>
/// <param name="IsCommand">Whether it changes the database instead of returning rows.</param>
/// <param name="Description">Explanation by the administrator, or null.</param>
internal sealed record LinkOperation(string Name, bool IsCommand, string? Description)
{
    /// <summary>Gets a value indicating whether the host can push this query's results.</summary>
    internal bool SupportsSnapshots { get; init; }

    /// <summary>Gets the largest number of rows in one answer, or null when the server does not tell it.</summary>
    internal long? Rows { get; init; }

    /// <summary>Gets the names and SQL types of the returned columns, empty when the server does not tell them.</summary>
    internal IReadOnlyList<SharedColumn> Columns { get; init; } = [];

    /// <summary>Gets the explorer entry.</summary>
    internal CatalogItem Item => new(CatalogKind.Operation, Name, null, Detail);

    /// <summary>Gets the text beside the name in the explorer. A command says that it is one.</summary>
    private string Detail => (IsCommand, string.IsNullOrWhiteSpace(Description)) switch
    {
        (true, true) => "command",
        (true, false) => $"command · {Description}",
        (false, true) => "query",
        _ => Description!,
    };

    /// <summary>Finds an operation in the list of a server.</summary>
    /// <param name="operations">Operations, or null when the server does not list them.</param>
    /// <param name="name">Name.</param>
    /// <returns>The operation, or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static LinkOperation? Find(LinkOperation[]? operations, string name) => Array.Find(operations ?? [], operation => operation.Name == name);
}
