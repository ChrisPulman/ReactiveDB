// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes effective session settings.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Session setting fields.</summary>
    private static readonly SqlMetadata SettingsMetadata = new("name value description input_type scope default_value");

    /// <summary>Reads one effective session setting.</summary>
    /// <param name="session">Current session.</param>
    /// <param name="name">Setting name.</param>
    /// <returns>Effective setting, or SQL null for a null name.</returns>
    /// <exception cref="FormatException">The name is not text.</exception>
    /// <exception cref="KeyNotFoundException">The setting is unknown.</exception>
    internal static object? CurrentSetting(SqlSession session, object? name)
    {
        if (name is null)
        {
            return null;
        }

        if (name is not string key)
        {
            throw new FormatException("CURRENT_SETTING requires a string name.");
        }

        var limits = session.Limits ?? SqlStatementLimits.Default;
        return key.ToUpperInvariant() switch
        {
            "BIGNUM_MAX_DIGITS" => limits.BigNumber?.Digits ?? SqlBigNumber.MaximumDigits,
            "BUFFER_MAX_ROWS" => limits.BufferRows,
            "RECURSIVE_MAX_BYTES" => limits.Bytes,
            "RECURSIVE_MAX_ITERATIONS" => limits.Iterations,
            "RECURSIVE_MAX_ROWS" => limits.Rows,
            "SCHEMA" => session.Path[0],
            "SEARCH_PATH" => string.Join(", ", session.Path),
            _ => throw new KeyNotFoundException($"Unknown session setting '{key}'."),
        };
    }

    /// <summary>Enumerates settings implemented by the session.</summary>
    /// <param name="session">Current session.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Effective settings.</returns>
    private static object?[][] SettingsRows(SqlSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        const string integer = "INTEGER";
        const string scope = "SESSION";
        var limits = session.Limits ?? SqlStatementLimits.Default;
        var path = session.Path;
        return
        [
            ["bignum_max_digits", limits.BigNumber?.Digits ?? SqlBigNumber.MaximumDigits, "Maximum digits allowed for BIGNUM values.", integer, scope, SqlBigNumber.MaximumDigits],
            ["buffer_max_rows", limits.BufferRows, "Maximum retained rows per supported sort, sample, window or percentage page.", integer, scope, SqlStatementLimits.Default.BufferRows],
            ["recursive_max_bytes", limits.Bytes, "Maximum cumulative logical bytes in a recursive query.", integer, scope, SqlStatementLimits.Default.Bytes],
            ["recursive_max_iterations", limits.Iterations, "Maximum recursive generation after the anchor.", integer, scope, SqlStatementLimits.Default.Iterations],
            ["recursive_max_rows", limits.Rows, "Maximum candidate rows in a recursive query.", integer, scope, SqlStatementLimits.Default.Rows],
            ["schema", path[0], "Schema used for unqualified creations.", "VARCHAR", scope, Schema],
            ["search_path", string.Join(", ", path), "Ordered schemas used for unqualified lookup.", "VARCHAR", scope, Schema],
        ];
    }
}
