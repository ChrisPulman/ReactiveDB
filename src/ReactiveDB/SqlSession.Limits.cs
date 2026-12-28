// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Statement settings owned by one database handle.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Maximum retained diagnostic entries.</summary>
    private const int MaximumLogCapacity = 65_536;

    /// <summary>Maximum workers of one parallel reduction.</summary>
    private const int MaximumWorkers = 16;

    /// <summary>Optional scope before a setting name.</summary>
    private const string ScopePattern = @"(?:(?<scope>SESSION|GLOBAL)\s+)?";

    /// <summary>Supported setting names.</summary>
    private const string SettingName = "(?<name>aggregate_workers|bignum_max_digits|buffer_max_rows|memory_limit|query_memory_bytes|query_spill_bytes|query_spill_directory"
        + "|recursive_max_iterations|recursive_max_rows|recursive_max_bytes|timezone|ieee_floating_point_ops|integer_division|arithmetic_profile"
        + "|enable_logging|logging_capacity|logging_level|logging_storage|logging_component|logging_flush)";

    /// <summary>Recognizes complete setting commands.</summary>
    private static readonly Regex SettingStatement = new(
        @"\A\s*(?:SET\s+" + ScopePattern + SettingName + @"\s*(?:=|TO\b)\s*(?<value>.+?)|RESET\s+" + ScopePattern + SettingName + @")\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking);

    /// <summary>Characters of values that need no quotes.</summary>
    private static readonly SearchValues<char> WordCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>Optional settings for this handle.</summary>
    private SqlStatementLimits? _limits;

    /// <summary>Gets the current overrides, or null for defaults.</summary>
    internal SqlStatementLimits? Limits => Volatile.Read(ref Settings._limits);

    /// <summary>Publishes the extension types of this handle. Setting commands keep them.</summary>
    /// <param name="types">Registered and stored types.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void UseTypes(SqlExtensionTypes types) => Update(limits => limits with { Types = types });

    /// <summary>Rejects a scope that has no effect on an embedded handle.</summary>
    /// <param name="match">Matched setting command.</param>
    /// <exception cref="FormatException">The statement requests a global setting.</exception>
    private static void RequireSession(Match match)
    {
        if (match.Groups["scope"].Value.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Settings belong to one database handle. Use SESSION or omit the scope.");
        }
    }

    /// <summary>Reads a positive byte count with an optional unit.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="text">Integer or size such as 128MB.</param>
    /// <returns>Number of bytes.</returns>
    /// <exception cref="FormatException">The value is not a positive 64-bit byte count.</exception>
    private static long ReadBytes(string name, string text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
        {
            try
            {
                bytes = checked((long)SqlParseFormattedBytes.Parse(text));
            }
            catch (Exception error) when (error is FormatException or OverflowException)
            {
                throw new FormatException($"{name} requires a positive 64-bit integer or a size such as '128MB'.", error);
            }
        }

        return bytes > 0 ? bytes : throw new FormatException($"{name} requires a positive 64-bit integer or a size such as '128MB'.");
    }

    /// <summary>Identifies settings that hold a 32-bit integer.</summary>
    /// <param name="name">Setting name.</param>
    /// <returns>Whether the setting has no text form.</returns>
    private static bool IsCount(string name) =>
        name.StartsWith("RECURSIVE_", StringComparison.Ordinal) || name is "AGGREGATE_WORKERS" or "BIGNUM_MAX_DIGITS" or "BUFFER_MAX_ROWS" or "LOGGING_CAPACITY";

    /// <summary>Validates an absolute directory path.</summary>
    /// <param name="path">Requested path.</param>
    /// <returns>Normalized path.</returns>
    /// <exception cref="FormatException">The path is not absolute.</exception>
    private static string ReadDirectory(string path) => System.IO.Path.IsPathFullyQualified(path) && !path.Contains('\0')
        ? System.IO.Path.GetFullPath(path)
        : throw new FormatException("query_spill_directory requires an absolute directory path.");

    /// <summary>Reads a positive integer limit.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="text">Integer text.</param>
    /// <returns>Limit.</returns>
    /// <exception cref="FormatException">The value is outside the range of the setting.</exception>
    private static int ReadCount(string name, string text)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 1)
        {
            throw new FormatException($"{name} requires a positive 32-bit integer.");
        }

        return name switch
        {
            "BIGNUM_MAX_DIGITS" when value > SqlBigNumber.MaximumDigits => throw new FormatException("bignum_max_digits requires an integer between 1 and 100000."),
            "AGGREGATE_WORKERS" when value > MaximumWorkers => throw new FormatException("aggregate_workers requires an integer between 1 and 16."),
            _ => value,
        };
    }

    /// <summary>Reads a boolean without accepting numeric or unknown aliases.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="text">Boolean text.</param>
    /// <returns>Validated boolean.</returns>
    /// <exception cref="FormatException">The value is not true or false.</exception>
    private static bool ReadBoolean(string name, string text) => bool.TryParse(text, out var value)
        ? value
        : throw new FormatException($"{name} requires TRUE or FALSE.");

    /// <summary>Reads the compatibility profile.</summary>
    /// <param name="text">Profile name.</param>
    /// <returns>Whether v1 rules apply.</returns>
    /// <exception cref="FormatException">The profile is unsupported.</exception>
    private static bool ReadArithmeticProfile(string text) => text.ToUpperInvariant() switch
    {
        "LEGACY" => false,
        "V1" => true,
        _ => throw new FormatException("arithmetic_profile requires 'legacy' or 'v1'."),
    };

    /// <summary>Reads a supported diagnostic log option.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="value">Option text.</param>
    /// <returns>Canonical option text.</returns>
    /// <exception cref="FormatException">The option is unsupported.</exception>
    private static string ReadLogOption(string name, string value)
    {
        var option = value.ToLowerInvariant();
        var valid = name switch
        {
            "LOGGING_LEVEL" => option is "debug" or "info" or "error",
            "LOGGING_STORAGE" => option is "memory" or "stderr" or "file",
            _ => option is "all" or "query" or "transaction" or "storage",
        };
        return valid ? option : throw new FormatException($"Invalid value for {name}: '{value}'.");
    }

    /// <summary>Applies one setting without changing other overrides.</summary>
    /// <param name="sql">Complete statement text.</param>
    /// <returns>Whether the statement set or reset a setting.</returns>
    /// <exception cref="FormatException">The scope or value is not allowed. The previous value stays in effect.</exception>
    private bool TryApplySetting(string sql)
    {
        var match = SettingStatement.Match(SqlComments.Normalize(sql));
        if (!match.Success)
        {
            return false;
        }

        RequireSession(match);
        var name = match.Groups["name"].Value.ToUpperInvariant();
        var input = match.Groups["value"];
        var value = input.Success ? SettingValue(name, input.Value.TrimEnd().TrimEnd(';').Trim()) : null;
        ApplySetting(name, value);
        return true;
    }

    /// <summary>Applies a validated setting name and its optional value.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="value">Value, or null to reset.</param>
    private void ApplySetting(string name, string? value)
    {
        if (name.StartsWith("LOGGING_", StringComparison.Ordinal) || name == "ENABLE_LOGGING")
        {
            ApplyLogSetting(name, value);
            return;
        }

        switch (name)
        {
            case "MEMORY_LIMIT" or "QUERY_MEMORY_BYTES":
                {
                    var bytes = value is null ? SqlStatementLimits.Default.QueryMemoryBytes : ReadBytes(name, value);
                    Update(limits => limits with { QueryMemoryBytes = bytes });
                    break;
                }

            case "QUERY_SPILL_BYTES":
                {
                    var bytes = value is null ? SqlStatementLimits.Default.QuerySpillBytes : ReadBytes(name, value);
                    Update(limits => limits with { QuerySpillBytes = bytes });
                    break;
                }

            case "QUERY_SPILL_DIRECTORY":
                {
                    var directory = value is null ? null : ReadDirectory(value);
                    Update(limits => limits with { QuerySpillDirectory = directory });
                    break;
                }

            case "TIMEZONE":
                {
                    var zone = value is null ? null : SqlSessionZone.Bind(value);
                    Update(limits => limits with { TimeZone = zone });
                    break;
                }

            default:
                {
                    ApplyArithmeticSetting(name, value);
                    break;
                }
        }
    }

    /// <summary>Validates and publishes a diagnostic log setting.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="value">Value, or null to reset.</param>
    /// <exception cref="FormatException">The value is invalid.</exception>
    private void ApplyLogSetting(string name, string? value)
    {
        var defaults = SqlLogSettings.Default;
        switch (name)
        {
            case "ENABLE_LOGGING":
                {
                    var enabled = value is null ? defaults.Enabled : ReadBoolean(name, value);
                    Log.Configure(settings => settings with { Enabled = enabled });
                    break;
                }

            case "LOGGING_CAPACITY":
                {
                    var capacity = value is null ? defaults.Capacity : ReadCount(name, value);
                    if (capacity > MaximumLogCapacity)
                    {
                        throw new FormatException("logging_capacity requires an integer between 1 and 65536.");
                    }

                    Log.Configure(settings => settings with { Capacity = capacity });
                    break;
                }

            case "LOGGING_LEVEL":
                {
                    var level = value is null ? defaults.Level : ReadLogOption(name, value);
                    Log.Configure(settings => settings with { Level = level });
                    break;
                }

            case "LOGGING_STORAGE":
                {
                    var storage = value is null ? defaults.Storage : ReadLogOption(name, value);
                    Log.Configure(settings => settings with { Storage = storage });
                    break;
                }

            case "LOGGING_COMPONENT":
                {
                    var component = value is null ? defaults.Component : ReadLogOption(name, value);
                    Log.Configure(settings => settings with { Component = component });
                    break;
                }

            default:
                {
                    var flush = value is null ? defaults.Flush : ReadBoolean(name, value);
                    Log.Configure(settings => settings with { Flush = flush });
                    break;
                }
        }
    }

    /// <summary>Applies arithmetic overrides or delegates a count setting.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="value">Value, or null to reset.</param>
    private void ApplyArithmeticSetting(string name, string? value)
    {
        switch (name)
        {
            case "IEEE_FLOATING_POINT_OPS":
                {
                    var enabled = value is null ? SqlStatementLimits.Default.IeeeFloatingPointOps : ReadBoolean(name, value);
                    Update(limits => limits with { IeeeFloatingPointOps = enabled });
                    break;
                }

            case "INTEGER_DIVISION":
                {
                    var enabled = value is null ? SqlStatementLimits.Default.IntegerDivision : ReadBoolean(name, value);
                    Update(limits => limits with { IntegerDivision = enabled });
                    break;
                }

            case "ARITHMETIC_PROFILE":
                {
                    var strict = value is null ? SqlStatementLimits.Default.StrictArithmetic : ReadArithmeticProfile(value);
                    Update(limits => limits with { StrictArithmetic = strict });
                    break;
                }

            default:
                {
                    SetLimit(name, value is null ? 0 : ReadCount(name, value));
                    break;
                }
        }
    }

    /// <summary>Evaluates a setting once and returns its text.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="expression">Bare word, literal or scalar expression.</param>
    /// <returns>Invariant text, which is empty for SQL null.</returns>
    /// <exception cref="FormatException">An integer setting received a string.</exception>
    private string SettingValue(string name, string expression)
    {
        if (!expression.AsSpan().ContainsAnyExcept(WordCharacters))
        {
            return expression;
        }

        var value = Evaluate(expression);
        return value is string && IsCount(name)
            ? throw new FormatException($"{name} requires an integer without quotes.")
            : Convert.ToString(value, CultureInfo.InvariantCulture)!;
    }

    /// <summary>Publishes one validated change under the session lock.</summary>
    /// <param name="change">Produces the updated snapshot.</param>
    private void Update(Func<SqlStatementLimits, SqlStatementLimits> change)
    {
        lock (_sessionGate)
        {
            PublishLimits(change(_limits ?? SqlStatementLimits.Default));
        }
    }

    /// <summary>Publishes an immutable snapshot under the session lock.</summary>
    /// <param name="name">Validated setting name.</param>
    /// <param name="value">Positive setting or zero for reset.</param>
    private void SetLimit(string name, int value)
    {
        var defaults = SqlStatementLimits.Default;
        lock (_sessionGate)
        {
            var current = _limits ?? defaults;
            var updated = name switch
            {
                "AGGREGATE_WORKERS" => current with { AggregateWorkers = value != 0 ? value : defaults.AggregateWorkers },
                "BUFFER_MAX_ROWS" => current with { BufferRows = value != 0 ? value : defaults.BufferRows },
                "RECURSIVE_MAX_ITERATIONS" => current with { Iterations = value != 0 ? value : defaults.Iterations },
                "RECURSIVE_MAX_ROWS" => current with { Rows = value != 0 ? value : defaults.Rows },
                "RECURSIVE_MAX_BYTES" => current with { Bytes = value != 0 ? value : defaults.Bytes },
                _ => current with { BigNumber = value is 0 or SqlBigNumber.MaximumDigits ? null : new SqlBigNumberLimit(value) },
            };
            PublishLimits(updated);
        }
    }

    /// <summary>Publishes settings while holding the session lock.</summary>
    /// <param name="limits">Updated snapshot.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PublishLimits(SqlStatementLimits limits) => Volatile.Write(ref _limits, limits == SqlStatementLimits.Default ? null : limits);
}
