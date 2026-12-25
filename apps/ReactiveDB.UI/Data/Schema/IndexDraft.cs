// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>An index whose parts arrive in separate catalog rows.</summary>
/// <param name="name">Index name.</param>
/// <param name="isUnique">Whether it rejects duplicates.</param>
/// <param name="isPrimary">Whether it enforces the primary key.</param>
internal sealed class IndexDraft(string name, bool isUnique, bool isPrimary)
{
    /// <summary>Parts as SQL, with prefix lengths and directions.</summary>
    private readonly List<string> _terms = [];

    /// <summary>Additional columns stored in the index.</summary>
    private readonly List<string> _included = [];

    /// <summary>Gets the index name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets a value indicating whether the index enforces the primary key.</summary>
    internal bool IsPrimary { get; } = isPrimary;

    /// <summary>Gets the names or expressions in index order.</summary>
    internal List<string> Parts { get; } = [];

    /// <summary>Gets a value indicating whether the index is a unique constraint over complete columns.</summary>
    internal bool IsKey { get; private set; } = true;

    /// <summary>Gets or sets the method, or null for the default.</summary>
    internal string? Method { get; set; }

    /// <summary>Gets or sets the condition of a partial index, or null.</summary>
    internal string? Filter { get; set; }

    /// <summary>Gets or sets the text before the parts when the source supplies no statement.</summary>
    internal string? Opening { get; set; }

    /// <summary>Gets or sets the statement that creates the index, or null.</summary>
    internal string? Definition { get; set; }

    /// <summary>Adds the next part.</summary>
    /// <param name="part">Column name or expression.</param>
    /// <param name="term">Part as SQL.</param>
    /// <param name="isKey">Whether the part can belong to a unique constraint.</param>
    internal void Add(string part, string term, bool isKey)
    {
        Parts.Add(part);
        _terms.Add(term);
        IsKey &= isKey;
    }

    /// <summary>Adds a column that is stored but not ordered.</summary>
    /// <param name="term">Column as SQL.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Include(string term) => _included.Add(term);

    /// <summary>Completes the index.</summary>
    /// <returns>The definition.</returns>
    internal IndexModel Build() => new(Name, isUnique, Parts, Method, Filter, Definition ?? Statement());

    /// <summary>Writes the statement from its parts.</summary>
    /// <returns>The statement, or null when the source gave no opening.</returns>
    private string? Statement()
    {
        if (Opening is null)
        {
            return null;
        }

        var sql = new StringBuilder(Opening).Append(" (").AppendJoin(", ", _terms).Append(')');
        if (_included.Count != 0)
        {
            _ = sql.Append(" INCLUDE (").AppendJoin(", ", _included).Append(')');
        }

        return Filter is null ? sql.ToString() : sql.Append(" WHERE ").Append(Filter).ToString();
    }
}
