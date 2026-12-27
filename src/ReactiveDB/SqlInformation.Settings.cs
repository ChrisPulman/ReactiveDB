// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes effective session settings.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Default arithmetic compatibility profile.</summary>
    private const string LegacyProfile = "legacy";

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

        return Setting(session, session.Limits ?? SqlStatementLimits.Default, key);
    }

    /// <summary>Reads a setting by name.</summary>
    /// <param name="session">Current session.</param>
    /// <param name="limits">Effective settings.</param>
    /// <param name="key">Setting name.</param>
    /// <returns>Effective setting.</returns>
    /// <exception cref="KeyNotFoundException">The setting is unknown.</exception>
    private static object Setting(SqlSession session, SqlStatementLimits limits, string key) =>
        key.ToUpperInvariant() switch
        {
            "AGGREGATE_WORKERS" => limits.AggregateWorkers,
            "ARITHMETIC_PROFILE" => limits.StrictArithmetic ? "v1" : LegacyProfile,
            "IEEE_FLOATING_POINT_OPS" => limits.IeeeFloatingPointOps,
            "INTEGER_DIVISION" => limits.IntegerDivision,
            "ENABLE_LOGGING" => session.Log.Settings.Enabled,
            "LOGGING_CAPACITY" => session.Log.Settings.Capacity,
            "LOGGING_LEVEL" => session.Log.Settings.Level,
            "LOGGING_STORAGE" => session.Log.Settings.Storage,
            "LOGGING_COMPONENT" => session.Log.Settings.Component,
            "LOGGING_FLUSH" => session.Log.Settings.Flush,
            "BIGNUM_MAX_DIGITS" => limits.BigNumber?.Digits ?? SqlBigNumber.MaximumDigits,
            "BUFFER_MAX_ROWS" => limits.BufferRows,
            "MEMORY_LIMIT" or "QUERY_MEMORY_BYTES" => limits.QueryMemoryBytes,
            "QUERY_SPILL_BYTES" => limits.QuerySpillBytes,
            "QUERY_SPILL_DIRECTORY" => limits.QuerySpillDirectory ?? Path.GetTempPath(),
            "RECURSIVE_MAX_BYTES" => limits.Bytes,
            "RECURSIVE_MAX_ITERATIONS" => limits.Iterations,
            "RECURSIVE_MAX_ROWS" => limits.Rows,
            "SCHEMA" => SqlQuotedNames.Decode(session.Path[0]),
            "SEARCH_PATH" => string.Join(", ", SqlQuotedNames.Decode(session.Path)),
            "TIMEZONE" => TimeZone(limits),
            _ => throw new KeyNotFoundException($"Unknown session setting '{key}'."),
        };

    /// <summary>Reads the effective zone name.</summary>
    /// <param name="limits">Effective settings.</param>
    /// <returns>IANA identifier.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string TimeZone(SqlStatementLimits limits) => limits.TimeZone?.Name ?? SqlSessionZone.Default;

    /// <summary>Enumerates settings implemented by the session.</summary>
    /// <param name="session">Current session.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Effective settings.</returns>
    private static object?[][] SettingsRows(SqlSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        const string integer = "INTEGER";
        const string varchar = "VARCHAR";
        const string boolean = "BOOLEAN";
        const string scope = "SESSION";
        var limits = session.Limits ?? SqlStatementLimits.Default;
        var log = session.Log.Settings;
        var logDefaults = SqlLogSettings.Default;
        var path = SqlQuotedNames.Decode(session.Path);
        return
        [
            ["aggregate_workers", limits.AggregateWorkers, "Maximum workers of a global integer reduction over one table.", integer, scope, SqlStatementLimits.Default.AggregateWorkers],
            ["arithmetic_profile", limits.StrictArithmetic ? "v1" : LegacyProfile, "Arithmetic compatibility profile: legacy or v1.", varchar, scope, LegacyProfile],
            ["ieee_floating_point_ops", limits.IeeeFloatingPointOps, "Use IEEE infinity and NaN for floating-point division by zero.", boolean, scope, true],
            ["integer_division", limits.IntegerDivision, "Truncate division of integral operands to an integer.", boolean, scope, false],
            ["bignum_max_digits", limits.BigNumber?.Digits ?? SqlBigNumber.MaximumDigits, "Maximum digits allowed for BIGNUM values.", integer, scope, SqlBigNumber.MaximumDigits],
            ["buffer_max_rows", limits.BufferRows, "Maximum retained rows per supported sort, sample, window or percentage page.", integer, scope, SqlStatementLimits.Default.BufferRows],
            ["enable_logging", log.Enabled, "Enable diagnostic logging.", boolean, scope, logDefaults.Enabled],
            ["logging_capacity", log.Capacity, "Maximum retained diagnostic log entries.", integer, scope, logDefaults.Capacity],
            ["logging_component", log.Component, "Diagnostic component filter.", varchar, scope, logDefaults.Component],
            ["logging_flush", log.Flush, "Flush diagnostic entries immediately.", boolean, scope, logDefaults.Flush],
            ["logging_level", log.Level, "Minimum diagnostic severity.", varchar, scope, logDefaults.Level],
            ["logging_storage", log.Storage, "Diagnostic log destination.", varchar, scope, logDefaults.Storage],
            ["query_memory_bytes", limits.QueryMemoryBytes, "Retained byte budget for spill-capable operators. Alias: memory_limit.", "BIGINT", scope, SqlStatementLimits.Default.QueryMemoryBytes],
            ["query_spill_bytes", limits.QuerySpillBytes, "Maximum live temporary file bytes per query enumeration.", "BIGINT", scope, SqlStatementLimits.Default.QuerySpillBytes],
            ["query_spill_directory", limits.QuerySpillDirectory ?? Path.GetTempPath(), "Directory for temporary query files.", varchar, scope, Path.GetTempPath()],
            ["recursive_max_bytes", limits.Bytes, "Maximum cumulative logical bytes in a recursive query.", integer, scope, SqlStatementLimits.Default.Bytes],
            ["recursive_max_iterations", limits.Iterations, "Maximum recursive generation after the anchor.", integer, scope, SqlStatementLimits.Default.Iterations],
            ["recursive_max_rows", limits.Rows, "Maximum candidate rows in a recursive query.", integer, scope, SqlStatementLimits.Default.Rows],
            ["schema", path[0], "Schema used for unqualified creations.", varchar, scope, Schema],
            ["search_path", string.Join(", ", path), "Ordered schemas used for unqualified lookup.", varchar, scope, Schema],
            ["TimeZone", TimeZone(limits), "IANA time zone for conversions of instants to local time.", varchar, scope, SqlSessionZone.Default],
        ];
    }
}
