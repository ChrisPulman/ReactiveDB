// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Declares explicitly granted read-only live tables without discovering providers or credentials.</summary>
[System.Diagnostics.DebuggerDisplay("Tables = {Tables.Count}")]
public sealed class SqlLiveDatabase
{
    /// <summary>Initializes a new instance of the <see cref="SqlLiveDatabase"/> class.</summary>
    /// <param name="tables">Local table names and zero-argument table readers.</param>
    /// <exception cref="ArgumentException">A reader requires arguments or a table name is duplicated.</exception>
    public SqlLiveDatabase(IEnumerable<KeyValuePair<string, ApplicationTableFunction>> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var copy = SqlSession.CreateRegistry<ApplicationTableFunction>();
        foreach (var table in tables)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(table.Key);
            ArgumentNullException.ThrowIfNull(table.Value);
            if (table.Value.ArgumentTypes.Count != 0)
            {
                throw new ArgumentException("Live attachment readers cannot require SQL arguments.", nameof(tables));
            }

            copy.Add(table.Key, table.Value.Bind([], CancellationToken.None));
        }

        Tables = copy;
        Metadata = copy.ToImmutableDictionary(
            static table => SqlQuotedNames.Encode(table.Key),
            static ITableState (table) => SqlApplicationTableSource.Describe(table.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gets the immutable granted table registry.</summary>
    internal Dictionary<string, ApplicationTableFunction> Tables { get; }

    /// <summary>Gets read-only definitions without rows, for schema discovery only.</summary>
    internal ImmutableDictionary<string, ITableState> Metadata { get; }
}
