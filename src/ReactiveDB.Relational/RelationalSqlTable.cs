// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Adapts parameterized live scans to declared SQL attachment tables.</summary>
public static class RelationalSqlTable
{
    /// <summary>Diagnostic without provider details or connection configuration.</summary>
    private const string ReaderFailure = "Live database reader failed.";

    /// <summary>Creates a statically rooted read-only SQL table reader.</summary>
    /// <param name="columns">Exact CLR types and remote column names in output order.</param>
    /// <param name="reader">A live adapter ScanAsync callback; identifiers and values must remain separate.</param>
    /// <returns>A zero-argument reader suitable for a <see cref="SqlLiveDatabase"/> grant.</returns>
    /// <remarks>Only exact integer comparisons push down. Text, decimal and floating comparisons remain local
    /// because provider collation, precision and special-value semantics can differ. Remote reads use independent
    /// provider connections and do not participate in the local transaction or its snapshot.</remarks>
    public static ApplicationTableFunction Create(
        IEnumerable<ApplicationTableColumn> columns,
        Func<RelationalScan, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(columns);
        var schema = new List<ApplicationTableColumn>(columns);
        var names = new string[schema.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = schema[index].Name;
        }

        return new("app_live", [], schema, Read);

        async IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan scan, [EnumeratorCancellation] CancellationToken token)
        {
            var filters = new List<RelationalFilter>();
            foreach (var filter in scan.Filters)
            {
                var column = schema[filter.Column];
                if (column.Type == typeof(int) || column.Type == typeof(long))
                {
                    filters.Add(new(column.Name, Comparison(filter.Operator), filter.Value));
                }
            }

            var options = new RelationalScan { Columns = names, Filters = filters };
            var cursor = Open(reader, options, token);
            try
            {
                while (await MoveNextAsync(cursor, token).ConfigureAwait(false))
                {
                    var values = new object?[schema.Count];
                    for (var index = 0; index < values.Length; index++)
                    {
                        values[index] = cursor.Current[schema[index].Name];
                    }

                    yield return new[] { values };
                }
            }
            finally
            {
                await CloseAsync(cursor, token).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Maps the closed set of application comparison operators.</summary>
    /// <param name="operation">Validated application filter operator.</param>
    /// <returns>The equivalent provider scan comparison.</returns>
    private static RelationalComparison Comparison(string operation) => operation switch
    {
        "=" => RelationalComparison.Equal,
        "<>" or "!=" => RelationalComparison.NotEqual,
        "<" => RelationalComparison.LessThan,
        "<=" => RelationalComparison.LessThanOrEqual,
        ">" => RelationalComparison.GreaterThan,
        _ => RelationalComparison.GreaterThanOrEqual,
    };

    /// <summary>Opens a provider sequence without retaining secret-bearing provider errors.</summary>
    /// <param name="reader">Granted live reader.</param>
    /// <param name="options">Parameterized scan.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>The owned cursor.</returns>
    /// <exception cref="InvalidOperationException">The live provider failed.</exception>
    private static IAsyncEnumerator<IReadOnlyDictionary<string, object?>> Open(
        Func<RelationalScan, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> reader,
        RelationalScan options,
        CancellationToken token)
    {
        try
        {
            return reader(options, token).GetAsyncEnumerator(token);
        }
        catch (Exception error)
        {
            throw Failure(error, token);
        }
    }

    /// <summary>Reads without exposing provider connection details.</summary>
    /// <param name="cursor">Owned provider cursor.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Whether a row is available.</returns>
    /// <exception cref="InvalidOperationException">The live provider failed.</exception>
    private static async ValueTask<bool> MoveNextAsync(IAsyncEnumerator<IReadOnlyDictionary<string, object?>> cursor, CancellationToken token)
    {
        try
        {
            return await cursor.MoveNextAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw Failure(error, token);
        }
    }

    /// <summary>Releases the provider cursor without exposing connection details.</summary>
    /// <param name="cursor">Owned provider cursor.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>The release operation.</returns>
    /// <exception cref="InvalidOperationException">The live provider failed.</exception>
    private static async ValueTask CloseAsync(IAsyncEnumerator<IReadOnlyDictionary<string, object?>> cursor, CancellationToken token)
    {
        try
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw Failure(error, token);
        }
    }

    /// <summary>Preserves cancellation classification without retaining provider diagnostics.</summary>
    /// <param name="error">Provider error, which may include credentials.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>A secret-free error without a nested provider exception.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Exception Failure(Exception error, CancellationToken token) =>
        error is OperationCanceledException ? new OperationCanceledException(token) : new InvalidOperationException(ReaderFailure);
}
