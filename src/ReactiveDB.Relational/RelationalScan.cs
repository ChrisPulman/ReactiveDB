// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a provider-quoted relational scan with parameterized filters and paging.</summary>
[System.Diagnostics.DebuggerDisplay("Offset = {Offset}, Limit = {Limit}")]
public sealed record RelationalScan
{
    /// <summary>Gets or initializes selected column names, or null to select all columns.</summary>
    public IReadOnlyList<string>? Columns { get; init; }

    /// <summary>Gets or initializes filters combined with logical AND.</summary>
    public IReadOnlyList<RelationalFilter> Filters { get; init; } = [];

    /// <summary>Gets or initializes ordering keys in precedence order.</summary>
    public IReadOnlyList<RelationalOrder> OrderBy { get; init; } = [];

    /// <summary>Gets or initializes the nonnegative row offset; a positive offset requires ordering.</summary>
    public long Offset { get; init; }

    /// <summary>Gets or initializes the optional positive row limit.</summary>
    public long? Limit { get; init; }
}
