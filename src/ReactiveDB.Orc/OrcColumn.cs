// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declares one nullable column in an ORC output schema.</summary>
/// <param name="Name">Nonblank column name without null characters.</param>
/// <param name="Kind">Exact physical and logical kind.</param>
[System.Diagnostics.DebuggerDisplay("{Name}: {Kind}")]
public sealed record OrcColumn(string Name, OrcColumnKind Kind)
{
    /// <summary>Gets or initializes child declarations in physical order. Lists have one element, maps have a key and value, structures have named fields and unions have one child per tag.</summary>
    public IReadOnlyList<OrcColumn> Children { get; init; } = [];

    /// <summary>Gets or initializes decimal precision from one through thirty-eight.</summary>
    public int Precision { get; init; } = 38;

    /// <summary>Gets or initializes decimal scale from zero through the declared precision.</summary>
    public int Scale { get; init; }
}
