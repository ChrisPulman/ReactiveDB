// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Resolves constraint declarations to physical SQLite index slots.</summary>
internal sealed partial class SqliteAutoIndex
{
    /// <summary>Applies alias, deduplication and WITHOUT ROWID rules in declaration order.</summary>
    /// <param name="info">Owning table.</param>
    /// <returns>Resolved physical slots.</returns>
    private Directory Bind(SqliteTableInfo info)
    {
        var directory = new Directory(info);
        Term[]? deferred = null;
        foreach (var (primary, terms) in _keys)
        {
            if (primary && !_inlineDescending && terms.Length == 1 && directory.IsInteger(terms[0].Name))
            {
                deferred = terms;
                continue;
            }

            directory.Register(terms, primary && info.WithoutRowId);
        }

        // SQLite converts a rowid alias to a storage key after processing the declared constraints.
        if (info.WithoutRowId && deferred is not null)
        {
            // SQLite synthesizes a bare column key when converting the integer alias to storage.
            deferred[0] = deferred[0] with { Collation = null };
            directory.Register(deferred, true);
        }

        return directory;
    }

    /// <summary>Indexes ordered column and collation sequences, ignoring direction for uniqueness equivalence.</summary>
    private sealed class Directory
    {
        /// <summary>Declared columns.</summary>
        private readonly Dictionary<string, SqliteColumnInfo> _columns;

        /// <summary>Each edge extends an interned key prefix by one column.</summary>
        private readonly Dictionary<(int Prefix, int Column, string Collation), int> _edges = [];

        /// <summary>Terminal prefix identifiers and their slots.</summary>
        private readonly Dictionary<int, int> _slots = [];

        /// <summary>Distinct key definitions in creation order.</summary>
        private readonly List<Term[]> _orders = [];

        /// <summary>Zero-based index of the WITHOUT ROWID storage key, absent for ordinary tables.</summary>
        private int _storage = -1;

        /// <summary>Initializes a new instance of the <see cref="Directory"/> class.</summary>
        /// <param name="info">Resolved table metadata.</param>
        internal Directory(SqliteTableInfo info)
        {
#if NET11_0_OR_GREATER
            _columns = [with(info.Columns.Count, SqliteNameComparer.Instance)];
#else
            _columns = new(info.Columns.Count, SqliteNameComparer.Instance);
#endif

            foreach (var column in info.Columns)
            {
                _columns.Add(column.Name, column);
            }
        }

        /// <summary>Checks the exact declared type required for a rowid alias.</summary>
        /// <param name="name">Primary key field.</param>
        /// <returns>Whether the type is INTEGER.</returns>
        internal bool IsInteger(string name)
        {
            var type = _columns[name].DeclaredType;
            return type.Equals("INTEGER", StringComparison.OrdinalIgnoreCase)
                || type.Equals("[INTEGER]", StringComparison.OrdinalIgnoreCase)
                || type.Equals("\"INTEGER\"", StringComparison.OrdinalIgnoreCase)
                || type.Equals("'INTEGER'", StringComparison.OrdinalIgnoreCase)
                || type.Equals("`INTEGER`", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Records one distinct physical index, preserving its first sort directions.</summary>
        /// <param name="terms">Declared terms.</param>
        /// <param name="reserved">Whether the slot belongs to the table itself.</param>
        /// <exception cref="InvalidDataException">A field is unknown.</exception>
        internal void Register(Term[] terms, bool reserved)
        {
            var prefix = 0;
            for (var index = 0; index < terms.Length; index++)
            {
                var term = terms[index];
                if (!_columns.TryGetValue(term.Name, out var column))
                {
                    throw new InvalidDataException("Unknown SQLite constraint column.");
                }

                var collation = SqliteGeneratedFunctions.AsciiCase(term.Collation ?? column.Collation, true);
                terms[index] = term with { Collation = collation };
                var edge = (prefix, column.Ordinal, collation);
                ref var next = ref CollectionsMarshal.GetValueRefOrAddDefault(_edges, edge, out var exists);
                if (!exists)
                {
                    next = _edges.Count;
                }

                prefix = next;
            }

            ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_slots, prefix, out var registered);
            if (!registered)
            {
                slot = _orders.Count;
                _orders.Add(terms);
            }

            if (reserved)
            {
                _storage = slot;
            }
        }

        /// <summary>Materializes a supported physical index order for binary search.</summary>
        /// <param name="slot">One-based catalog slot, or null for the table tree.</param>
        /// <param name="fields">Optional indexed column destination.</param>
        /// <returns>Collation and direction pairs.</returns>
        /// <exception cref="NotSupportedException">Missing or reserved index.</exception>
        internal (string Collation, bool Descending)[] Order(int? slot, List<SqliteIndexField>? fields = null)
        {
            var terms = SelectTerms(slot);
            var result = new (string Collation, bool Descending)[terms.Length];
            for (var index = 0; index < terms.Length; index++)
            {
                var term = terms[index];

                fields?.Add(new(_columns[term.Name], null));
                result[index] = (term.Collation!, term.Descending);
            }

            return result;
        }

        /// <summary>Resolves the requested index or the reserved primary storage slot.</summary>
        /// <param name="slot">One-based index number, or null for primary storage.</param>
        /// <returns>Bound physical terms.</returns>
        /// <exception cref="NotSupportedException">The slot is missing or reserved.</exception>
        private Term[] SelectTerms(int? slot)
        {
            var selected = slot.HasValue ? slot.Value - 1 : _storage;
            if (selected < 0 || selected >= _orders.Count || (slot.HasValue && selected == _storage))
            {
                throw new NotSupportedException(Unsupported);
            }

            return _orders[selected];
        }
    }
}
