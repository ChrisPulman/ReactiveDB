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
        var result = new SqlTable(layout, new(definition, new(source.Data.Current.Version + 1, rows)));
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

        return result;

        void Restore(SqlUniqueIndex projection, bool unique)
        {
            var columns = Array.ConvertAll(projection.Positions, position => source.Layout.Columns[position].Name);
            result.AddIndex(projection.Name!, columns, unique, token);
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
                throw new InvalidOperationException($"Column '{name}' contains nulls.");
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

            var row = layout.Build(values, null);
            if (!rows.TryAdd(row.Key, row))
            {
                throw new InvalidOperationException("Schema change would introduce duplicate primary keys.");
            }
        }

        return rows.ToImmutable();
    }
}
