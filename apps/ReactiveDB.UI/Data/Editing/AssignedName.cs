// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Writes the names of stored columns where they receive values.</summary>
internal static class AssignedName
{
    /// <summary>Characters of names that need no quotes.</summary>
    private static readonly SearchValues<char> _word = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>Writes a name. ReactiveDB wants no quotes, also for a stored column named like a reserved word, which no new column could use.</summary>
    /// <param name="name">Name of a stored column.</param>
    /// <param name="dialect">Writes other names.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>The SQL name.</returns>
    internal static string Write(string name, ISqlDialect dialect, ProviderDialect? provider) =>
        provider is null && !name.AsSpan().ContainsAnyExcept(_word) ? name : dialect.Declared(name);
}
