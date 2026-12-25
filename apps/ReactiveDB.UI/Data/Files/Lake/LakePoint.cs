// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>A state of a table with a history.</summary>
/// <param name="Id">Delta Lake version or Iceberg snapshot, or null.</param>
/// <param name="Reference">Iceberg branch or tag, which can move, or null.</param>
internal sealed record LakePoint(long? Id, string? Reference = null)
{
    /// <summary>Gets the newest state.</summary>
    internal static LakePoint Current { get; } = new(null, null);

    /// <summary>Gets a value indicating whether this is the newest state, whatever it is.</summary>
    internal bool IsCurrent => Id is null && Reference is null;
}
