// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>A read-only, host-controlled capability session over a pinned catalog and supplied streams.</summary>
/// <remarks>No catalog relation is granted initially. Registration does not grant access. SQL cannot change grants or open external resources.</remarks>
[System.Diagnostics.DebuggerDisplay("Grants = {_grants.Count}, Generation = {_generation}")]
public sealed class RestrictedSqlSession
{
    /// <summary>Pinned catalog, without inherited external services.</summary>
    private readonly DatabaseSnapshot _snapshot;

    /// <summary>Serializes capability mutations and statement binding.</summary>
    private readonly Lock _gate = new();

    /// <summary>Host-supplied lazy relations.</summary>
    private readonly Dictionary<string, ISqlSource> _sources = SqlSession.CreateRegistry<ISqlSource>();

    /// <summary>Explicit SELECT capabilities.</summary>
#if NET11_0_OR_GREATER
    private readonly HashSet<string> _grants = [with(StringComparer.OrdinalIgnoreCase)];
#else
    private readonly HashSet<string> _grants = new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Revocation epoch captured at statement binding.</summary>
    private long _generation;

    /// <summary>Initializes a new instance of the <see cref="RestrictedSqlSession"/> class.</summary>
    /// <param name="snapshot">Catalog visible only through explicit host grants.</param>
    public RestrictedSqlSession(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
    }

    /// <summary>Registers a lazy caller-supplied stream without reading or granting it.</summary>
    /// <param name="name">Relation name.</param>
    /// <param name="table">Declared columns and lazy rows. The caller owns their lifetime.</param>
    /// <exception cref="ArgumentException">The source name or schema is invalid or already registered.</exception>
    public void RegisterSource(string name, SqlFileTable table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(table.Names);
        ArgumentNullException.ThrowIfNull(table.Types);
        ArgumentNullException.ThrowIfNull(table.Rows);
        if (table.Names.Length == 0 || table.Names.Length != table.Types.Length)
        {
            throw new ArgumentException("Source columns and declarations must have the same nonzero length.", nameof(table));
        }

        var columns = new Dictionary<string, Func<object?[], object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < table.Names.Length; index++)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(table.Names[index]);
            var position = index;
            columns.Add(table.Names[index], SqlDeclaredReader<object?[]>.Bind(row => row[position], table.Types[index]));
        }

        lock (_gate)
        {
            _sources.Add(name, new Source(table.Rows, columns));
            if (_grants.Remove(name))
            {
                _generation++;
            }
        }
    }

    /// <summary>Grants SELECT on one registered stream or catalog relation.</summary>
    /// <param name="name">Exact relation identity. An alias does not create a grant.</param>
    public void Grant(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_gate)
        {
            if (!_sources.ContainsKey(name))
            {
                _ = _snapshot.ResolveTable(name);
            }

            _ = _grants.Add(name);
        }
    }

    /// <summary>Revokes one host grant and invalidates statements already bound under it.</summary>
    /// <param name="name">Granted relation.</param>
    public void Revoke(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_gate)
        {
            if (_grants.Remove(name))
            {
                _generation++;
            }
        }
    }

    /// <summary>Binds every input before reading any source. Each delivery rechecks revocation.</summary>
    /// <param name="sql">Read-only query.</param>
    /// <param name="cancellationToken">Statement cancellation.</param>
    /// <returns>Authorized rows.</returns>
    public IAsyncEnumerable<Row> QuerySql(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        lock (_gate)
        {
            sql = SqlQuotedNames.Lower(SqlComments.Prepare(sql, cancellationToken));
            var result = CatalogQuery.Execute(sql, new(Resolve, 0), cancellationToken);
            return Deliver(result.Rows, _generation, cancellationToken);
        }
    }

    /// <summary>Authorizes a physical leaf, including dependencies expanded through views.</summary>
    /// <param name="name">Bound relation name.</param>
    /// <returns>Authorized source.</returns>
    /// <exception cref="UnauthorizedAccessException">The source has no explicit capability.</exception>
    private ISqlSource Resolve(string name)
    {
        lock (_gate)
        {
            if (!_grants.Contains(name))
            {
                throw new UnauthorizedAccessException("The session has no grant for this source.");
            }

            return _sources.TryGetValue(name, out var source) ? source : _snapshot.ResolveTable(name);
        }
    }

    /// <summary>Rejects rows from a statement whose capability epoch has expired.</summary>
    /// <param name="generation">Epoch at binding.</param>
    /// <exception cref="UnauthorizedAccessException">A grant was revoked after binding.</exception>
    private void Check(long generation)
    {
        lock (_gate)
        {
            if (_generation != generation)
            {
                throw new UnauthorizedAccessException("Session access changed during result delivery.");
            }
        }
    }

    /// <summary>Checks capabilities before accessing a source and before publishing each row.</summary>
    /// <param name="rows">Bound statement.</param>
    /// <param name="generation">Epoch at binding.</param>
    /// <param name="token">Combined statement and consumer cancellation.</param>
    /// <returns>Authorized result rows.</returns>
    private async IAsyncEnumerable<Row> Deliver(IAsyncEnumerable<Row> rows, long generation, [EnumeratorCancellation] CancellationToken token)
    {
        Check(generation);
        var cursor = rows.GetAsyncEnumerator(token);
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                Check(generation);
                var moved = await cursor.MoveNextAsync().ConfigureAwait(false);
                Check(generation);
                if (!moved)
                {
                    yield break;
                }

                yield return cursor.Current;
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Projects a supplied stream without invoking it at bind time.</summary>
    /// <param name="rows">Caller-owned lazy input.</param>
    /// <param name="columns">Copied schema readers.</param>
    private sealed class Source(IAsyncEnumerable<object?[]> rows, Dictionary<string, Func<object?[], object?>> columns) : ISqlSource
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
            SqlExtensions.Bind(rows, statement, columns, cancellationToken);
    }
}
