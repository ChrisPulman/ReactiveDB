// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.UI.Data;

/// <summary>A live relational database reached through its adapter.</summary>
/// <param name="dialect">Adapter details.</param>
/// <param name="connectionString">Provider settings, including any password.</param>
/// <param name="name">Display name.</param>
/// <param name="location">Location without credentials.</param>
internal sealed class ProviderSession(ProviderDialect dialect, string connectionString, string name, string location) : IDataSession
{
    /// <summary>Rows written by one INSERT.</summary>
    private const int InsertRows = 500;

    /// <summary>Values bound by one INSERT, within the limit of every supported server.</summary>
    private const int InsertValues = 2000;

    /// <summary>Opens a new connection for each operation.</summary>
    private readonly RelationalDatabase _database = dialect.Connect(connectionString);

    /// <inheritdoc/>
    public string Name { get; } = name;

    /// <inheritdoc/>
    public string Adapter => dialect.Name;

    /// <inheritdoc/>
    public string Location { get; } = location;

    /// <inheritdoc/>
    public bool CanImport => true;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <inheritdoc/>
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => parent switch
    {
        null => SchemasAsync(cancellationToken),
        { Kind: CatalogKind.Schema } => RelationsAsync(parent.Name, cancellationToken),
        _ => ColumnsAsync(parent, cancellationToken),
    };

    /// <inheritdoc/>
    public async ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        // Servers accept whole scripts, so procedures and trigger bodies are never split at their inner semicolons.
        if (SqlScript.Classify(sql) is StatementKind.Query or StatementKind.Returning)
        {
            return new(ResultSet.FromRecords(project => _database.QuerySqlAsync(sql, null, project, cancellationToken)), 0, 1);
        }

        var affected = await _database.ExecuteSqlAsync(sql, null, cancellationToken).ConfigureAwait(false);
        return new(null, Math.Max(affected, 0), 1);
    }

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation, int limit)
    {
        var target = relation.Schema is { } schema ? $"{dialect.Quote(schema)}.{dialect.Quote(relation.Name)}" : dialect.Quote(relation.Name);
        return dialect.UsesTop ? $"SELECT TOP ({limit}) * FROM {target};" : $"SELECT * FROM {target} LIMIT {limit};";
    }

    /// <inheritdoc/>
    public async ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        var target = dialect.Quote(table);
        var names = Array.ConvertAll(rows.Names, column => dialect.Quote(column));
        var columns = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            columns[index] = $"{names[index]} {dialect.Types.For(rows.Types[index])}";
        }

        _ = await _database.ExecuteSqlAsync($"CREATE TABLE {target} ({string.Join(", ", columns)})", null, cancellationToken).ConfigureAwait(false);
        try
        {
            return await InsertAsync($"INSERT INTO {target} ({string.Join(", ", names)}) VALUES ", rows, progress, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // MySQL commits table creation implicitly, so every dialect removes its own unfinished table instead of relying on rollback.
            _ = await _database.ExecuteSqlAsync($"DROP TABLE {target}", null, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        if (dialect == ProviderDialect.Sqlite)
        {
            // Pooled SQLite handles would otherwise keep the closed file locked on Windows.
            using var connection = new SqliteConnection(connectionString);
            SqliteConnection.ClearPool(connection);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Finds a value whose spelling differs between adapters.</summary>
    /// <param name="row">Catalog row with case-insensitive names.</param>
    /// <param name="names">Candidate names.</param>
    /// <returns>The first text value.</returns>
    private static string? Text(IReadOnlyDictionary<string, object?> row, params ReadOnlySpan<string> names)
    {
        foreach (var candidate in names)
        {
            if (row.TryGetValue(candidate, out var value) && value is not null)
            {
                return CellText.Format(value);
            }
        }

        return null;
    }

    /// <summary>Appends one row of markers and binds its values.</summary>
    /// <param name="sql">Statement being built.</param>
    /// <param name="parameters">Destination values.</param>
    /// <param name="row">Typed row.</param>
    private void Append(StringBuilder sql, Dictionary<string, object?> parameters, object?[] row)
    {
        var separator = '(';
        foreach (var value in row)
        {
            _ = sql.Append(separator);
            separator = ',';
            if (value is null)
            {
                // An untyped null parameter is text on SQL Server and cannot be stored in a binary column.
                _ = sql.Append("NULL");
                continue;
            }

            var name = $"@p{parameters.Count.ToString(CultureInfo.InvariantCulture)}";
            _ = sql.Append(name);
            parameters.Add(name, dialect.Convert(value));
        }

        _ = sql.Append(')');
    }

    /// <summary>Writes rows in groups.</summary>
    /// <param name="prefix">INSERT text before the values.</param>
    /// <param name="rows">Typed rows.</param>
    /// <param name="progress">Stored row count.</param>
    /// <param name="cancellationToken">Stops the import.</param>
    /// <returns>The number of stored rows.</returns>
    private async ValueTask<long> InsertAsync(string prefix, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var capacity = Math.Clamp(InsertValues / rows.Types.Length, 1, InsertRows);
        var sql = new StringBuilder(prefix);
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        var pending = 0;
        long stored = 0;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (pending != 0)
            {
                _ = sql.Append(',');
            }

            Append(sql, parameters, row);
            pending++;
            if (pending == capacity)
            {
                await FlushAsync().ConfigureAwait(false);
            }
        }

        if (pending != 0)
        {
            await FlushAsync().ConfigureAwait(false);
        }

        return stored;

        async ValueTask FlushAsync()
        {
            _ = await _database.ExecuteSqlAsync(sql.ToString(), parameters, cancellationToken).ConfigureAwait(false);
            stored += pending;
            progress.Report(stored);
            pending = 0;
            sql.Length = prefix.Length;
            parameters.Clear();
        }
    }

    /// <summary>Lists schemas.</summary>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Schema entries.</returns>
    private async IAsyncEnumerable<CatalogItem> SchemasAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var names = _database.QuerySqlAsync(dialect.SchemaSql, null, static record => record.GetString(0), cancellationToken);
        await foreach (var schema in names.ConfigureAwait(false))
        {
            yield return new(CatalogKind.Schema, schema, schema);
        }
    }

    /// <summary>Lists tables and views.</summary>
    /// <param name="schema">Schema name.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Relation entries.</returns>
    private async IAsyncEnumerable<CatalogItem> RelationsAsync(string schema, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in dialect.Tables(_database, schema, cancellationToken).ConfigureAwait(false))
        {
            var type = Text(row, "table_type", "type") ?? string.Empty;
            var kind = type.Contains("VIEW", StringComparison.OrdinalIgnoreCase) ? CatalogKind.View : CatalogKind.Table;
            yield return new(kind, Text(row, "table_name", "name") ?? string.Empty, schema);
        }
    }

    /// <summary>Lists columns.</summary>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Column entries.</returns>
    private async IAsyncEnumerable<CatalogItem> ColumnsAsync(CatalogItem relation, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in dialect.Columns(_database, relation.Name, relation.Schema ?? string.Empty, cancellationToken).ConfigureAwait(false))
        {
            yield return new(CatalogKind.Column, Text(row, "column_name", "name") ?? string.Empty, relation.Schema, Text(row, "column_type", "data_type", "type"));
        }
    }
}
