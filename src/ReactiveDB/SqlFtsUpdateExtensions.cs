// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;

namespace ReactiveDB;

/// <summary>Maintains positional indexes across table versions.</summary>
internal static class SqlFtsUpdateExtensions
{
    /// <summary>Joins non-null text cells, reusing the original string for a single cell.</summary>
    /// <param name="row">Source document.</param>
    /// <param name="fields">Text positions.</param>
    /// <returns>Combined document text.</returns>
    internal static string Text(SqlRecord row, List<int> fields)
    {
        string? first = null;
        StringBuilder? result = null;
        foreach (var field in fields)
        {
            if (row.Values[field] is not string value)
            {
                continue;
            }

            if (first is null)
            {
                first = value;
                continue;
            }

            result ??= new StringBuilder(first);
            _ = result.Append(' ').Append(value);
        }

        return result?.ToString() ?? first ?? string.Empty;
    }

    /// <summary>Updates the full-text index bound to a SQL table.</summary>
    /// <param name="definition">Bound full-text definition.</param>
    extension(SqlFtsDefinition definition)
    {
        /// <summary>Applies changed table rows to a private full-text snapshot.</summary>
        /// <param name="index">Previous full-text snapshot.</param>
        /// <param name="layout">Row layout used to resolve document and text columns.</param>
        /// <param name="before">Rows before the statement.</param>
        /// <param name="after">Rows after the statement.</param>
        /// <param name="keys">Changed row identities.</param>
        /// <param name="token">Operation cancellation.</param>
        /// <returns>A new validated index or the original index when indexed data is unchanged.</returns>
        /// <exception cref="FormatException">A document key is null or duplicated or a column is invalid.</exception>
        /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
        internal FullTextExpressionIndex Apply(
            FullTextExpressionIndex index,
            SqlLayout layout,
            ImmutableDictionary<object, SqlRecord> before,
            ImmutableDictionary<object, SqlRecord> after,
            ICollection<object> keys,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var keyPosition = layout.Selectors.IndexOf(definition.Key);
            if (keyPosition < 0)
            {
                throw new FormatException("Unknown full-text document key column.");
            }

            layout.ValidateIndex([keyPosition]);
            var fields = definition.ResolveFields(layout, keyPosition);
            var removed = new List<object>();
            var added = new List<KeyValuePair<object, string>>();
            foreach (var key in keys)
            {
                token.ThrowIfCancellationRequested();
                _ = before.TryGetValue(key, out var original);
                _ = after.TryGetValue(key, out var current);
                var oldId = original is null ? null : DocumentId(original, keyPosition);
                var newId = current is null ? null : DocumentId(current, keyPosition);
                if (Unchanged(original, current, keyPosition, fields))
                {
                    continue;
                }

                if (oldId is not null)
                {
                    removed.Add(oldId);
                }

                if (newId is not null)
                {
                    added.Add(new(newId, Text(current!, fields)));
                }
            }

            token.ThrowIfCancellationRequested();
            if (removed.Count == 0 && added.Count == 0)
            {
                return index;
            }

            try
            {
                return index.Apply(removed, added, token);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException("Full-text document keys must be non-null and unique.", exception);
            }
        }
    }

    /// <summary>Requires a non-null document key from a converted row.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="position">Document key column.</param>
    /// <returns>The document key.</returns>
    /// <exception cref="FormatException">The document key is null.</exception>
    private static object DocumentId(SqlRecord row, int position) => row.Values[position] is { } value
        ? value
        : throw new FormatException("Full-text document keys must be non-null and unique.");

    /// <summary>Checks whether indexed text cells are unchanged.</summary>
    /// <param name="left">Previous row.</param>
    /// <param name="right">Candidate row.</param>
    /// <param name="key">Document identifier position.</param>
    /// <param name="fields">Indexed text positions.</param>
    /// <returns>Whether all indexed text cells match.</returns>
    private static bool Unchanged(SqlRecord? left, SqlRecord? right, int key, List<int> fields)
    {
        if (left is null || right is null || !Equals(left.Values[key], right.Values[key]))
        {
            return false;
        }

        foreach (var field in fields)
        {
            if (!string.Equals(left.Values[field] as string, right.Values[field] as string, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
