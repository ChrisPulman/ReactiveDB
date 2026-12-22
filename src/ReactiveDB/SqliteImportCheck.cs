// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Recreates portable domain checks using only resolved columns and typed constants.</summary>
/// <param name="tokens">SQLite tokens inside CHECK.</param>
/// <param name="table">Source metadata with validated destination identifiers.</param>
/// <param name="profiles">Observed storage classes.</param>
internal ref struct SqliteImportCheck(string[] tokens, SqliteTableInfo table, SqliteStorageProfile[] profiles)
{
    /// <summary>Bounds recursion and keeps the predicate within the destination term budget.</summary>
    private const int MaximumTokens = 256;

    /// <summary>Accommodates common comparisons and ranges in one allocation.</summary>
    private const int InitialCapacity = 48;

    /// <summary>Discarded in full if any term is unsupported.</summary>
    private readonly StringBuilder _sql = new("CHECK (", InitialCapacity);

    /// <summary>Next symbol to consume.</summary>
    private int _index;

    /// <summary>Gets the current symbol or a sentinel at the end.</summary>
    private readonly string Current => _index < tokens.Length ? tokens[_index] : string.Empty;

    /// <summary>Translates a complete predicate without evaluating source SQL.</summary>
    /// <returns>A destination constraint or null for an unsupported expression.</returns>
    internal string? Translate() =>
        tokens.Length <= MaximumTokens && Expression() && _index == tokens.Length ? _sql.Append(')').ToString() : null;

    /// <summary>Preserves conjunction and disjunction order and SQL precedence.</summary>
    /// <returns>Whether every factor was portable.</returns>
    private bool Expression()
    {
        while (Factor())
        {
            if (Take("AND"))
            {
                _ = _sql.Append(" AND ");
            }
            else if (Take("OR"))
            {
                _ = _sql.Append(" OR ");
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads prefix negation, a parenthesized group or a column predicate.</summary>
    /// <returns>Whether the factor is supported.</returns>
    private bool Factor()
    {
        while (Take("NOT"))
        {
            _ = _sql.Append("NOT ");
        }

        if (Take("("))
        {
            _ = _sql.Append('(');
            return Expression() && Emit(")");
        }

        var name = Current.AsSpan();
        if (name.Length >= 2 && name[0] is '"' or '`' or '[')
        {
            name = name[1..^1];
        }

        return Column(name);
    }

    /// <summary>Resolves the source name before emitting a quoted binding.</summary>
    /// <param name="name">Unquoted identifier.</param>
    /// <returns>Whether the column and comparison are portable.</returns>
    private bool Column(ReadOnlySpan<char> name)
    {
        foreach (var column in table.Columns)
        {
            if (!name.Equals(column.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _index++;
            _ = _sql.Append('"').Append(column.Name).Append('"');
            if (Take("IS"))
            {
                _ = _sql.Append(Take("NOT") ? " IS NOT " : " IS ");
                return Emit("NULL");
            }

            return column.Affinity is SqliteAffinity.Integer or SqliteAffinity.Numeric
                && profiles[column.Ordinal].Declaration(column.Affinity) == "BIGINT" && IntegerPredicate();
        }

        return false;
    }

    /// <summary>Parses integer comparisons, inclusive ranges and nonempty membership lists.</summary>
    /// <returns>Whether the entire comparison was translated.</returns>
    private bool IntegerPredicate()
    {
        var negate = Take("NOT");
        if (negate)
        {
            _ = _sql.Append(" NOT");
        }

        if (Take("BETWEEN"))
        {
            _ = _sql.Append(" BETWEEN ");
            return Integer() && Take("AND") && SecondBound();
        }

        if (Take("IN"))
        {
            _ = _sql.Append(" IN (");
            return Take("(") && Members();
        }

        return !negate && Comparison() && Integer();
    }

    /// <summary>Reads the upper endpoint.</summary>
    /// <returns>Whether the endpoint is a signed integer.</returns>
    private bool SecondBound()
    {
        _ = _sql.Append(" AND ");
        return Integer();
    }

    /// <summary>Reads a comma-separated list of constants.</summary>
    /// <returns>Whether the list is complete and portable.</returns>
    private bool Members()
    {
        while (Integer())
        {
            if (!Take(","))
            {
                return Emit(")");
            }

            _ = _sql.Append(", ");
        }

        return false;
    }

    /// <summary>Normalizes SQLite equality spellings to destination operators.</summary>
    /// <returns>Whether the operator is supported.</returns>
    private bool Comparison()
    {
        var first = Current;
        _index++;
        var comparison = first switch
        {
            "<" when Take("=") => "<=",
            "<" => Take(">") ? "<>" : "<",
            ">" => Take("=") ? ">=" : ">",
            "!" when Take("=") => "<>",
            "=" => "=",
            _ => null,
        };
        if (first == "=")
        {
            _ = Take("=");
        }

        _ = _sql.Append(' ').Append(comparison).Append(' ');
        return comparison is not null;
    }

    /// <summary>Accepts decimal magnitudes up to the asymmetric signed limits.</summary>
    /// <returns>Whether a canonical integer was emitted.</returns>
    private bool Integer()
    {
        var negative = Take("-");
        if (!negative)
        {
            _ = Take("+");
        }

        if (!ulong.TryParse(Current, NumberStyles.None, CultureInfo.InvariantCulture, out var magnitude)
            || magnitude > (negative ? (ulong)long.MaxValue + 1 : long.MaxValue))
        {
            return false;
        }

        _index++;
        if (negative)
        {
            _ = _sql.Append('-');
        }

        _ = _sql.Append(CultureInfo.InvariantCulture, $"{magnitude}");
        return true;
    }

    /// <summary>Consumes and emits a required canonical symbol.</summary>
    /// <param name="symbol">Expected symbol.</param>
    /// <returns>Whether it was present.</returns>
    private bool Emit(string symbol)
    {
        _ = _sql.Append(symbol);
        return Take(symbol);
    }

    /// <summary>Consumes a matching symbol.</summary>
    /// <param name="symbol">Expected symbol.</param>
    /// <returns>Whether it was present.</returns>
    private bool Take(string symbol)
    {
        if (!Current.Equals(symbol, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _index++;
        return true;
    }
}
