// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Groups row keys by text that is equal under one collation.</summary>
internal sealed class SqlCollatedIndex : SqlMethodIndex
{
    /// <summary>Estimated bytes of one row key in a group.</summary>
    private const int EntryBytes = 96;

    /// <summary>Row keys by collated text.</summary>
    private readonly ImmutableDictionary<string, ImmutableHashSet<object>> _groups;

    /// <summary>Indexed rows.</summary>
    private readonly long _count;

    /// <summary>Initializes a new instance of the <see cref="SqlCollatedIndex"/> class.</summary>
    /// <param name="definition">Stored declaration.</param>
    /// <param name="position">Text column position.</param>
    /// <param name="column">Text column.</param>
    /// <exception cref="FormatException">The column does not store text.</exception>
    internal SqlCollatedIndex(SqlMethodDefinition definition, int position, SqlColumn column)
        : this(definition, position, ImmutableDictionary.Create<string, ImmutableHashSet<object>>(definition.Collation), 0)
    {
        if (!column.Stores("VARCHAR"))
        {
            throw new FormatException($"A collated index requires a VARCHAR column. '{SqlQuotedNames.Decode(column.Name)}' is {column.TypeName}.");
        }
    }

    /// <summary>Initializes a new instance of the <see cref="SqlCollatedIndex"/> class for another table version.</summary>
    /// <param name="definition">Stored declaration.</param>
    /// <param name="position">Text column position.</param>
    /// <param name="groups">Row keys by collated text.</param>
    /// <param name="count">Indexed rows.</param>
    private SqlCollatedIndex(SqlMethodDefinition definition, int position, ImmutableDictionary<string, ImmutableHashSet<object>> groups, long count)
        : base(definition, position)
    {
        _groups = groups;
        _count = count;
    }

    /// <inheritdoc/>
    internal override bool Pending => false;

    /// <inheritdoc/>
    internal override long EntryCount => _count;

    /// <inheritdoc/>
    internal override long EstimatedBytes => _count * EntryBytes;

    /// <summary>Gets the function name that matches predicate terms with this collation.</summary>
    internal string Function => SqlPredicateTerms.Collated(Definition.Collation!);

    /// <summary>Finds the rows whose text is equal to a constant.</summary>
    /// <param name="text">Compared text.</param>
    /// <returns>Row keys.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ImmutableHashSet<object> Find(string text) => _groups.GetValueOrDefault(text, []);

    /// <inheritdoc/>
    internal override SqlMethodIndex Apply(Records before, Records after, ICollection<object> keys, CancellationToken token)
    {
        var builder = _groups.ToBuilder();
        var count = _count;
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            var old = Text(before, key);
            var next = Text(after, key);
            if (Definition.Collation!.Equals(old, next))
            {
                continue;
            }

            if (old is not null)
            {
                var remaining = builder[old].Remove(key);
                builder[old] = remaining;
                if (remaining.IsEmpty)
                {
                    _ = builder.Remove(old);
                }

                count--;
            }

            if (next is null)
            {
                continue;
            }

            builder[next] = builder.GetValueOrDefault(next, []).Add(key);
            count++;
        }

        return new SqlCollatedIndex(Definition, Position, builder.ToImmutable(), count);
    }

    /// <inheritdoc/>
    internal override void Prepare(Records rows, CancellationToken token) => token.ThrowIfCancellationRequested();

    /// <inheritdoc/>
    protected override SqlMethodIndex Rename(SqlMethodDefinition renamed) => new SqlCollatedIndex(renamed, Position, _groups, _count);

    /// <summary>Reads the indexed text of one row.</summary>
    /// <param name="rows">Row version.</param>
    /// <param name="key">Row key.</param>
    /// <returns>Text, or null for a missing row or a null value.</returns>
    private string? Text(Records rows, object key) => rows.TryGetValue(key, out var row) ? (string?)row.Values[Position] : null;
}
