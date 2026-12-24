// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Statement limits owned by one database handle.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Supported setting names.</summary>
    private const string LimitName = "(?<name>bignum_max_digits|buffer_max_rows|recursive_max_iterations|recursive_max_rows|recursive_max_bytes)";

    /// <summary>Recognizes complete limit commands.</summary>
    private static readonly Regex LimitStatement = new(
        @"\A\s*(?:SET\s+" + LimitName + @"\s*(?:=|TO\b)\s*(?<value>[0-9]+)|RESET\s+" + LimitName + @")\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Optional settings for this handle.</summary>
    private SqlStatementLimits? _limits;

    /// <summary>Gets the current overrides, or null for defaults.</summary>
    internal SqlStatementLimits? Limits => Volatile.Read(ref _limits);

    /// <summary>Applies one setting without changing other overrides.</summary>
    /// <param name="sql">Complete statement text.</param>
    /// <returns>Whether the statement set or reset a limit.</returns>
    /// <exception cref="FormatException">A setting is outside its allowed range.</exception>
    private bool TryApplyLimit(string sql)
    {
        var match = LimitStatement.Match(SqlComments.Normalize(sql));
        if (!match.Success)
        {
            return false;
        }

        var name = match.Groups["name"].Value.ToUpperInvariant();
        var input = match.Groups["value"];
        var value = 0;
        if (input.Success && (!int.TryParse(input.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < 1))
        {
            throw new FormatException($"{name} requires a positive 32-bit integer.");
        }

        if (name == "BIGNUM_MAX_DIGITS" && value > SqlBigNumber.MaximumDigits)
        {
            throw new FormatException("bignum_max_digits requires an integer between 1 and 100000.");
        }

        SetLimit(name, value);
        return true;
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
                "BUFFER_MAX_ROWS" => current with { BufferRows = value != 0 ? value : defaults.BufferRows },
                "RECURSIVE_MAX_ITERATIONS" => current with { Iterations = value != 0 ? value : defaults.Iterations },
                "RECURSIVE_MAX_ROWS" => current with { Rows = value != 0 ? value : defaults.Rows },
                "RECURSIVE_MAX_BYTES" => current with { Bytes = value != 0 ? value : defaults.Bytes },
                _ => current with { BigNumber = value is 0 or SqlBigNumber.MaximumDigits ? null : new SqlBigNumberLimit(value) },
            };
            Volatile.Write(ref _limits, updated == defaults ? null : updated);
        }
    }
}
