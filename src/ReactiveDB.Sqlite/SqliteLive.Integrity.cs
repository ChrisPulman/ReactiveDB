// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Reads live SQLite integrity diagnostics.</summary>
public static partial class SqliteLive
{
    /// <summary>Shared mapping for both diagnostic statements.</summary>
    private static readonly Func<IDataRecord, IReadOnlyDictionary<string, object?>> ReadMessage = ProjectMessage;

    /// <summary>Checks the integrity of an attached SQLite database.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="maximumErrors">Maximum number of errors to report, which must be positive.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Rows containing a message, including <c>ok</c> when no errors are found.</returns>
    /// <exception cref="ArgumentNullException">The database or schema is null.</exception>
    /// <exception cref="ArgumentException">The schema is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The maximum error count is not positive.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> IntegrityCheckAsync(
        RelationalDatabase database,
        string schema,
        int maximumErrors,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var name = Quote(schema);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumErrors);
        var sql = string.Create(CultureInfo.InvariantCulture, $"PRAGMA {name}.integrity_check({maximumErrors})");
        return database.ReadCatalogAsync(sql, null, ReadMessage, cancellationToken);
    }

    /// <summary>Runs a faster integrity check on an attached SQLite database.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <param name="maximumErrors">Maximum number of errors to report, which must be positive.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Rows containing a message, including <c>ok</c> when no errors are found.</returns>
    /// <exception cref="ArgumentNullException">The database or schema is null.</exception>
    /// <exception cref="ArgumentException">The schema is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The maximum error count is not positive.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuickCheckAsync(
        RelationalDatabase database,
        string schema,
        int maximumErrors,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var name = Quote(schema);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumErrors);
        var sql = string.Create(CultureInfo.InvariantCulture, $"PRAGMA {name}.quick_check({maximumErrors})");
        return database.ReadCatalogAsync(sql, null, ReadMessage, cancellationToken);
    }

    /// <summary>Normalizes both SQLite diagnostic column names.</summary>
    /// <param name="row">One SQLite diagnostic.</param>
    /// <returns>A detached message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IReadOnlyDictionary<string, object?> ProjectMessage(IDataRecord row) =>
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["message"] = row.GetValue(0) };
}
