// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Where the values of a source column go.</summary>
/// <param name="Position">Position in the source.</param>
/// <param name="Source">Name in the source.</param>
/// <param name="Name">Name in the destination.</param>
/// <param name="Type">Type in the destination.</param>
/// <param name="IsIncluded">Whether the column is imported.</param>
/// <param name="IsKey">Whether the column identifies a row.</param>
internal sealed record ImportColumn(int Position, string Source, string Name, string Type, bool IsIncluded, bool IsKey)
{
    /// <summary>Gets the types that suit the values without and with a key, or null when the type does not depend on it.</summary>
    internal (string Plain, string Keyed)? Suggested { get; init; }

    /// <summary>Adds the column to the key or removes it. A suggested type changes with it, because servers limit the length of a key. A type that the user wrote stays.</summary>
    /// <param name="isKey">Whether the column identifies a row.</param>
    /// <returns>Column.</returns>
    internal ImportColumn WithKey(bool isKey) => Suggested is var (plain, keyed) && Type == (IsKey ? keyed : plain)
        ? this with { IsKey = isKey, Type = isKey ? keyed : plain }
        : this with { IsKey = isKey };
}
