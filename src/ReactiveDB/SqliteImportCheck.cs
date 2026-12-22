// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Recreates portable domain checks using only resolved columns and typed constants.</summary>
/// <param name="tokens">SQLite tokens inside CHECK.</param>
/// <param name="table">Source metadata with validated destination identifiers.</param>
/// <param name="profiles">Observed storage classes.</param>
internal ref struct SqliteImportCheck(string[] tokens, SqliteTableInfo table, SqliteStorageProfile[] profiles)
{
    /// <summary>Binary64 destination type.</summary>
    private const string RealType = "DOUBLE";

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

        if (Resolve() is not { } column)
        {
            return Reversed();
        }

        WriteColumn(column);
        var type = NumericType(column);
        if (Take("IS"))
        {
            return Identity(type);
        }

        if (Take("ISNULL"))
        {
            _ = _sql.Append(" IS NULL");
            return true;
        }

        var negate = Take("NOT");
        if (negate ? Take("NULL") : Take("NOTNULL"))
        {
            _ = _sql.Append(" IS NOT NULL");
            return true;
        }

        return type is not null && Predicate(type, negate);
    }

    /// <summary>Resolves a name against validated metadata without evaluating source text.</summary>
    /// <returns>The bound column or null for a literal or unknown identifier.</returns>
    private readonly SqliteColumnInfo? Resolve()
    {
        var name = Current.AsSpan();
        if (name.Length >= 2 && name[0] is '"' or '`' or '[')
        {
            name = name[1..^1];
        }

        foreach (var column in table.Columns)
        {
            if (name.Equals(column.Name, StringComparison.OrdinalIgnoreCase))
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Consumes a validated source column.</summary>
    /// <param name="column">Resolved field.</param>
    private void WriteColumn(SqliteColumnInfo column)
    {
        _index++;
        _ = _sql.Append('"').Append(column.Name).Append('"');
    }

    /// <summary>Requires matching source affinity and observed destination representation.</summary>
    /// <param name="column">Source metadata.</param>
    /// <returns>Numeric destination domain or null for incompatible storage.</returns>
    private readonly string? NumericType(SqliteColumnInfo column) =>
        (column.Affinity, profiles[column.Ordinal].Declaration(column.Affinity)) switch
        {
            (SqliteAffinity.Integer or SqliteAffinity.Numeric, "BIGINT") => "BIGINT",
            (SqliteAffinity.Real, RealType) => RealType,
            _ => null,
        };

    /// <summary>Reads a signed literal on the left of a comparison.</summary>
    /// <returns>Whether the right side binds to a compatible column.</returns>
    private bool Reversed()
    {
        var negative = Sign();
        var literal = Current;
        _index++;
        if (Comparison() is not { } op || Resolve() is not { } column || NumericType(column) is not { } type
            || !SqliteCheckNumber.Append(_sql, literal, negative, type == RealType))
        {
            return false;
        }

        _ = _sql.Append(' ').Append(op).Append(' ');
        WriteColumn(column);
        return true;
    }

    /// <summary>Normalizes null tests and SQLite null-safe comparisons.</summary>
    /// <param name="type">Numeric domain when available.</param>
    /// <returns>Whether both sides have compatible semantics.</returns>
    private bool Identity(string? type)
    {
        var negate = Take("NOT");
        if (Take("DISTINCT"))
        {
            if (!Take("FROM"))
            {
                return false;
            }

            negate = !negate;
        }

        if (Take("NULL"))
        {
            _ = _sql.Append(negate ? " IS NOT NULL" : " IS NULL");
            return true;
        }

        _ = _sql.Append(negate ? " IS DISTINCT FROM " : " IS NOT DISTINCT FROM ");
        return type is not null && Operand(type);
    }

    /// <summary>Parses comparisons, inclusive ranges and nonempty membership lists.</summary>
    /// <param name="type">Left numeric domain.</param>
    /// <param name="negate">Whether NOT precedes the operator.</param>
    /// <returns>Whether all operands bind safely.</returns>
    private bool Predicate(string type, bool negate)
    {
        if (negate)
        {
            _ = _sql.Append(" NOT");
        }

        if (Take("BETWEEN"))
        {
            _ = _sql.Append(" BETWEEN ");
            return Operand(type) && Emit(" AND ") && Operand(type);
        }

        if (Take("IN"))
        {
            _ = _sql.Append(" IN (");
            return Take("(") && Members(type);
        }

        if (negate || Comparison() is not { } op)
        {
            return false;
        }

        _ = _sql.Append(' ').Append(op).Append(' ');
        return Operand(type);
    }

    /// <summary>Reads a comma-separated list of numeric operands.</summary>
    /// <param name="type">Left numeric domain.</param>
    /// <returns>Whether the list is nonempty and complete.</returns>
    private bool Members(string type)
    {
        while (Operand(type))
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
    /// <returns>Canonical comparison or null for an unsupported operator.</returns>
    private string? Comparison()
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

        return comparison;
    }

    /// <summary>Accepts a compatible column or an exactly representable constant.</summary>
    /// <param name="type">Left numeric domain.</param>
    /// <returns>Whether the operand can be preserved.</returns>
    private bool Operand(string type)
    {
        if (Take("NULL"))
        {
            _ = _sql.Append("NULL");
            return true;
        }

        if (Resolve() is { } column)
        {
            WriteColumn(column);
            return NumericType(column) == type;
        }

        var negative = Sign();
        var literal = Current;
        _index++;
        return SqliteCheckNumber.Append(_sql, literal, negative, type == RealType);
    }

    /// <summary>Consumes at most one unary sign.</summary>
    /// <returns>Whether the literal is negative.</returns>
    private bool Sign()
    {
        if (Take("-"))
        {
            return true;
        }

        _ = Take("+");
        return false;
    }

    /// <summary>Consumes and emits a required canonical symbol.</summary>
    /// <param name="symbol">Expected symbol.</param>
    /// <returns>Whether it was present.</returns>
    private bool Emit(string symbol)
    {
        _ = _sql.Append(symbol);
        return Take(symbol.Trim());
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
