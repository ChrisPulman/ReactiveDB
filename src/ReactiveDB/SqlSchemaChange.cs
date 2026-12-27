// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Builds a private SQL table version for an atomic schema change.</summary>
internal static class SqlSchemaChange
{
    /// <summary>Shares immutable rows for metadata edits or validates a rewritten row set.</summary>
    /// <param name="source">Original table.</param>
    /// <param name="edit">Parsed alteration.</param>
    /// <param name="local">Whether this is the edited table itself.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Replacement with complete indexes.</returns>
    internal static SqlTable Build(SqlTable source, SqlAlter edit, bool local, CancellationToken token)
    {
        ValidateFullText(source, edit, local);
        var layout = new SqlLayout(new SqlSchemaText(source.Layout, edit, local).Render());
        if (!local || !edit.RewritesRows)
        {
            if (local && edit.Parts["required"].Value.Equals("SET", StringComparison.OrdinalIgnoreCase))
            {
                ValidateRequired(source, edit.Column, token);
            }

            return source.Rebind(layout);
        }

        var rows = Rewrite(source, layout, edit, token);
        var definition = new TableDefinition<object, SqlRecord>(edit.Source, static row => row.Key);
        var result = new SqlTable(layout, new(definition, new(source.Data.Current.Version + 1, rows)), source.ObjectId) { PersistObjectId = source.PersistObjectId };
        if (layout.EmptyIndexes.Length != 0)
        {
            result.RecoverIndexes(null, ((IDictionary<object, SqlRecord>)rows).Keys, token);
        }

        for (var index = source.Layout.EmptyIndexes.Length; index < source.Indexes.Length; index++)
        {
            Restore(source.Indexes[index], true);
        }

        foreach (var lookup in source.Lookups)
        {
            Restore(lookup.Projection, false);
        }

        result.RestoreMethods(source, token);
        result.SetFullText(source.FullText, token);
        return result;

        void Restore(SqlUniqueIndex projection, bool unique)
        {
            var columns = projection.Fields(source.Layout.Columns);
            result.AddIndex(projection.Name!, columns, unique, token, projection.Guard);
        }
    }

    /// <summary>Rejects edits that invalidate referenced full-text columns before rewriting rows.</summary>
    /// <param name="source">Original table.</param>
    /// <param name="edit">Requested schema edit.</param>
    /// <param name="local">Whether this table is directly edited.</param>
    /// <exception cref="InvalidOperationException">A full-text column would be renamed, removed or retyped.</exception>
    private static void ValidateFullText(SqlTable source, SqlAlter edit, bool local)
    {
        if (!local || source.FullText is not { } definition || edit.Column.Length == 0
            || !(edit.Parts["remove"].Success || edit.Parts["rename"].Success || edit.Parts["type"].Success))
        {
            return;
        }

        CheckReference(source, edit, definition);
    }

    /// <summary>Checks the key and explicit or wildcard text fields.</summary>
    /// <param name="source">Indexed table.</param>
    /// <param name="edit">Column change.</param>
    /// <param name="definition">Current definition.</param>
    /// <exception cref="InvalidOperationException">The column participates in full-text search.</exception>
    private static void CheckReference(SqlTable source, SqlAlter edit, SqlFtsDefinition definition)
    {
        var referenced = definition.Key.Equals(edit.Column, StringComparison.OrdinalIgnoreCase)
            || Array.Exists(definition.Fields, field => field.Equals(edit.Column, StringComparison.OrdinalIgnoreCase));
        if (!referenced && definition.Fields is ["*"])
        {
            referenced = Array.Exists(source.Layout.Columns, column => column.Name.Equals(edit.Column, StringComparison.OrdinalIgnoreCase) && SqlFtsDefinition.IsText(column));
        }

        if (referenced)
        {
            throw new InvalidOperationException("Drop the full-text index before changing a referenced column.");
        }
    }

    /// <summary>Checks the old column without allocating replacement rows.</summary>
    /// <param name="source">Starting table.</param>
    /// <param name="name">Column becoming mandatory.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">A stored value is null.</exception>
    private static void ValidateRequired(SqlTable source, string name, CancellationToken token)
    {
        var position = source.Layout.Selectors.IndexOf(name);
        foreach (var pair in source.Data.Current.Rows)
        {
            token.ThrowIfCancellationRequested();
            if (pair.Value.Values[position] is null)
            {
                throw new InvalidOperationException($"Column '{SqlQuotedNames.Decode(name)}' contains nulls.");
            }
        }
    }

    /// <summary>Applies a bound conversion or default to every original row.</summary>
    /// <param name="source">Original table.</param>
    /// <param name="layout">New schema.</param>
    /// <param name="edit">Requested edit.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Fully validated primary index.</returns>
    /// <exception cref="InvalidOperationException">Primary key collision.</exception>
    private static ImmutableDictionary<object, SqlRecord> Rewrite(SqlTable source, SqlLayout layout, SqlAlter edit, CancellationToken token)
    {
        var offsets = Array.ConvertAll(layout.Columns, column => source.Layout.Selectors.IndexOf(column.Name));
        var expression = edit.Parts["using"];
        var convert = expression.Success
            ? new SqlExpression<SqlRecord>(expression.Value, new(source.Layout.Selectors, StringComparer.OrdinalIgnoreCase)).Bind()
            : null;
        var target = layout.Selectors.IndexOf(edit.Column);
        var rows = ImmutableDictionary.CreateBuilder<object, SqlRecord>();
        foreach (var pair in source.Data.Current.Rows)
        {
            token.ThrowIfCancellationRequested();
            var values = new object?[offsets.Length];
            for (var index = 0; index < offsets.Length; index++)
            {
                var offset = offsets[index];
                values[index] = offset < 0 ? SqlSequenceCall.Resolve(layout.Columns[index].DefaultValue, edit.Transaction) : pair.Value.Values[offset];
            }

            if (convert is not null)
            {
                values[target] = convert(pair.Value);
            }
            else if (target >= 0)
            {
                _ = SqlUnavailableValue.Require(values[target]);
            }

            var row = layout.Build(values, null);
            if (!rows.TryAdd(row.Key, row))
            {
                throw new InvalidOperationException("Schema change would introduce duplicate primary keys.");
            }
        }

        return rows.ToImmutable();
    }
}
