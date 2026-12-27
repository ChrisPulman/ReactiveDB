// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>An immutable access path that belongs to one table version.</summary>
/// <param name="definition">Stored declaration.</param>
/// <param name="position">Indexed column position.</param>
#if NET11_0_OR_GREATER
internal closed class SqlMethodIndex(SqlMethodDefinition definition, int position)
#else
internal abstract class SqlMethodIndex(SqlMethodDefinition definition, int position)
#endif
{
    /// <summary>Gets the stored declaration.</summary>
    internal SqlMethodDefinition Definition => definition;

    /// <summary>Gets the indexed column position.</summary>
    internal int Position => position;

    /// <summary>Gets a value indicating whether a query must build the structure first.</summary>
    internal abstract bool Pending { get; }

    /// <summary>Gets the number of indexed entries in the built structure.</summary>
    internal abstract long EntryCount { get; }

    /// <summary>Gets the estimated retained bytes of the built structure.</summary>
    internal abstract long EstimatedBytes { get; }

    /// <summary>Creates an index without building its structure.</summary>
    /// <param name="definition">Declaration.</param>
    /// <param name="layout">Table declaration.</param>
    /// <returns>An index without entries.</returns>
    /// <exception cref="FormatException">The column does not exist or has an unsupported type.</exception>
    internal static SqlMethodIndex Create(SqlMethodDefinition definition, SqlLayout layout)
    {
        var position = layout.Selectors.IndexOf(definition.Column);
        if (position < 0)
        {
            throw new FormatException($"Unknown column '{SqlQuotedNames.Decode(definition.Column)}' in index '{SqlQuotedNames.Decode(definition.Name)}'.");
        }

        var column = layout.Columns[position];
        return definition.Method switch
        {
            SqlMethodDefinition.Spatial => new SqlSpatialIndex(definition, position, column),
            SqlMethodDefinition.Neighbor => new SqlVectorIndex(definition, position, column),
            SqlMethodDefinition.Collated => new SqlCollatedIndex(definition, position, column),
            _ => throw new FormatException($"Unknown index method '{definition.Method}'."),
        };
    }

    /// <summary>Applies one changed row set to every index.</summary>
    /// <param name="indexes">Indexes of the earlier version.</param>
    /// <param name="before">Earlier rows.</param>
    /// <param name="after">Current rows.</param>
    /// <param name="keys">Changed row keys.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Indexes of the current version.</returns>
    internal static SqlMethodIndex[] Update(SqlMethodIndex[] indexes, Records before, Records after, ICollection<object> keys, CancellationToken token)
    {
        if (indexes.Length == 0 || keys.Count == 0)
        {
            return indexes;
        }

        var result = new SqlMethodIndex[indexes.Length];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = indexes[index].Definition.Stale ? indexes[index] : indexes[index].Apply(before, after, keys, token);
        }

        return result;
    }

    /// <summary>Keeps the structure after a column or table was renamed.</summary>
    /// <param name="layout">Declaration with the same column positions.</param>
    /// <returns>Rebound index.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlMethodIndex Rebind(SqlLayout layout) => Rename(definition with { Column = layout.Columns[position].Name });

    /// <summary>Describes the index for a plan.</summary>
    /// <returns>Index name and expression.</returns>
    internal string Describe() => $"{definition.Name} ({definition.Expression})";

    /// <summary>Applies changed rows to a current index.</summary>
    /// <param name="before">Earlier rows.</param>
    /// <param name="after">Current rows.</param>
    /// <param name="keys">Changed row keys.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Index of the current version.</returns>
    internal abstract SqlMethodIndex Apply(Records before, Records after, ICollection<object> keys, CancellationToken token);

    /// <summary>Builds the structure before it is published.</summary>
    /// <param name="rows">Current rows.</param>
    /// <param name="token">Cancellation token.</param>
    internal abstract void Prepare(Records rows, CancellationToken token);

    /// <summary>Copies the index with another declaration.</summary>
    /// <param name="renamed">Declaration for the same column.</param>
    /// <returns>Copied index.</returns>
    protected abstract SqlMethodIndex Rename(SqlMethodDefinition renamed);
}
