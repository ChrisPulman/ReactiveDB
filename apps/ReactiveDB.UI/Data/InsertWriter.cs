// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Adds rows with INSERT statements.</summary>
internal static class InsertWriter
{
    /// <summary>Rows added by one statement, the most that SQL Server accepts.</summary>
    private const int GroupRows = 1000;

    /// <summary>Values bound by one statement, within the limit of SQL Server.</summary>
    private const int GroupValues = 2000;

    /// <summary>Characters and bytes sent by one statement, so that it fits into the packets of a MySQL server.</summary>
    private const int GroupSize = 1_000_000;

    /// <summary>Rows between two progress reports.</summary>
    private const int ReportRows = 1000;

    /// <summary>Adds rows one by one with a single prepared statement, which is fastest for a file.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="prefix">Statement before the values.</param>
    /// <param name="source">Rows, positioned on the first one.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of rows.</returns>
    internal static async ValueTask<long> WriteEachAsync(
        ProviderConnection connection,
        string prefix,
        IAsyncEnumerator<object?[]> source,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        var names = Array.ConvertAll(source.Current, static _ => string.Empty);
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = Marker(index);
        }

        var command = connection.Command($"{prefix}({string.Join(',', names)})", null);
        await using var owned = command.ConfigureAwait(false);
        var parameters = Array.ConvertAll(names, _ => command.CreateParameter());
        for (var index = 0; index < names.Length; index++)
        {
            parameters[index].ParameterName = names[index];
            _ = command.Parameters.Add(parameters[index]);
        }

        long stored = 0;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = 0; index < parameters.Length; index++)
            {
                connection.Bind(parameters[index], source.Current[index]);
            }

            _ = await command.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
            stored++;
            if (stored % ReportRows == 0)
            {
                progress.Report(stored);
            }
        }
        while (await source.MoveNextAsync().ConfigureAwait(false));

        progress.Report(stored);
        return stored;
    }

    /// <summary>Adds several rows with each statement, which saves round trips to a server.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="prefix">Statement before the values.</param>
    /// <param name="types">Declared types of the columns.</param>
    /// <param name="source">Rows, positioned on the first one.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of rows.</returns>
    internal static async ValueTask<long> WriteGroupsAsync(
        ProviderConnection connection,
        string prefix,
        string[] types,
        IAsyncEnumerator<object?[]> source,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        var capacity = Math.Clamp(GroupValues / source.Current.Length, 1, GroupRows);
        var writers = connection.Dialect == ProviderDialect.SqlServer ? Array.ConvertAll(types, SqlServerShape.Writer) : [];
        var sql = new StringBuilder(prefix);
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        long stored = 0;
        var hasRow = true;
        while (hasRow)
        {
            var pending = 0;
            long size = 0;
            while (hasRow && pending < capacity && size < GroupSize)
            {
                size += Append(sql, parameters, source.Current, writers);
                pending++;
                hasRow = await source.MoveNextAsync().ConfigureAwait(false);
            }

            sql.Length--;
            _ = await connection.ExecuteAsync(sql.ToString(), parameters, cancellationToken).ConfigureAwait(false);
            stored += pending;
            progress.Report(stored);
            sql.Length = prefix.Length;
            parameters.Clear();
        }

        return stored;
    }

    /// <summary>Appends one row of markers and binds its values.</summary>
    /// <param name="sql">Statement being built.</param>
    /// <param name="parameters">Destination values.</param>
    /// <param name="row">Typed row.</param>
    /// <param name="writers">Functions that write the markers of a SQL Server, or an empty list.</param>
    /// <returns>The approximate size of long values.</returns>
    private static long Append(StringBuilder sql, Dictionary<string, object?> parameters, object?[] row, Func<object, string, string>[] writers)
    {
        long size = 0;
        for (var index = 0; index < row.Length; index++)
        {
            var value = row[index];
            _ = sql.Append(index == 0 ? '(' : ',');
            if (value is null)
            {
                // An untyped null parameter is text on SQL Server and cannot be stored in a binary column.
                _ = sql.Append("NULL");
                continue;
            }

            var name = Marker(parameters.Count);
            _ = sql.Append(index < writers.Length ? writers[index](value, name) : name);
            parameters.Add(name, value);
            size += value switch
            {
                string text => text.Length,
                byte[] bytes => bytes.Length,
                _ => 0,
            };
        }

        _ = sql.Append("),");
        return size;
    }

    /// <summary>Names a parameter.</summary>
    /// <param name="index">Zero-based position.</param>
    /// <returns>The marker.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Marker(int index) => $"@p{index.ToString(CultureInfo.InvariantCulture)}";
}
