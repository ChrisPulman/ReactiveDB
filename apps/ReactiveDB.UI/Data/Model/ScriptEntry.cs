// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>A view or function of a script.</summary>
/// <param name="Item">Catalog entry.</param>
/// <param name="Definition">Query of the view, statement of the function, or null when the source hides it.</param>
/// <param name="View">Definition of the view, or null for a function.</param>
internal sealed record ScriptEntry(CatalogItem Item, string? Definition, TableModel? View = null)
{
    /// <summary>Gets a value indicating whether triggers of the tables call the function.</summary>
    internal bool IsTrigger { get; init; }

    /// <summary>Gets a value indicating whether the statement also changes an existing function.</summary>
    internal bool CanReplace
    {
        get
        {
            var tokens = new SqlTokens(Definition ?? string.Empty);
            return tokens.MoveNext() && tokens.Is("CREATE") && tokens.MoveNext() && tokens.Is("OR");
        }
    }

    /// <summary>Reports whether the definition mentions one of several names.</summary>
    /// <param name="names">Names without a schema.</param>
    /// <returns>Whether at least one appears.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Uses(HashSet<string> names) => StoredToken.Read(Definition ?? string.Empty).Exists(token => token.IsName && names.Contains(token.Text));
}
