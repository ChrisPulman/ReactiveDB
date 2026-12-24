// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parses positional and named full-text options.</summary>
internal sealed partial class SqlExpression<T>
{
    /// <summary>Reads required operands and normalizes constant full-text options.</summary>
    /// <returns>Two required readers, or six readers when options are supplied.</returns>
    /// <exception cref="FormatException">Missing operands or invalid option syntax.</exception>
    private List<Func<T, object?>> FullTextArguments()
    {
        const int required = 2;
        const int total = SqlFtsSearch.OptionArity;
        const double saturation = 1.2;
        const double length = 0.75;
        var args = new List<Func<T, object?>>();
        var assigned = 0;
        var positional = 0;
        var named = false;
        while (_current != ")")
        {
            var index = FullTextArgumentIndex(ref positional, ref named);
            if (index >= total || (assigned & (1 << index)) != 0)
            {
                throw new FormatException("MATCH_BM25 has too many operands or a duplicate option.");
            }

            assigned |= 1 << index;
            if (index < required)
            {
                args.Add(Value());
            }
            else
            {
                if (args.Count == required)
                {
                    args.Add(new SqlLiteralReader<T>(null).Read);
                    args.Add(new SqlLiteralReader<T>(saturation).Read);
                    args.Add(new SqlLiteralReader<T>(length).Read);
                    args.Add(new SqlLiteralReader<T>(true).Read);
                }

                args[index] = FullTextOption();
            }

            if (_current != ",")
            {
                break;
            }

            Advance();
            if (_current == ")")
            {
                throw new FormatException("MATCH_BM25 requires an operand after a comma.");
            }
        }

        if (positional < required)
        {
            throw new FormatException("MATCH_BM25 requires key and query operands.");
        }

        Require(")");
        return args;
    }

    /// <summary>Resolves an optional name while enforcing argument ordering.</summary>
    /// <param name="positional">Number of positional operands already read.</param>
    /// <param name="named">Whether a named option has been encountered.</param>
    /// <returns>Canonical argument index.</returns>
    /// <exception cref="FormatException">Invalid argument ordering or option name.</exception>
    private int FullTextArgumentIndex(ref int positional, ref bool named)
    {
        var suffix = text.AsSpan(_offset).TrimStart();
        var assignment = suffix.StartsWith(":=", StringComparison.Ordinal) ? ":=".Length : 0;
        if (suffix.StartsWith("=", StringComparison.Ordinal))
        {
            assignment = 1;
        }

        if (assignment == 0)
        {
            if (named)
            {
                throw new FormatException("MATCH_BM25 positional operands cannot follow named options.");
            }

            return positional++;
        }

        const int required = 2;
        if (positional < required)
        {
            throw new FormatException("MATCH_BM25 requires positional key and query operands before options.");
        }

        const int saturation = 3;
        const int normalization = 4;
        const int mode = 5;
        named = true;
        var index = _current.ToUpperInvariant() switch
        {
            "FIELDS" => required,
            "K" => saturation,
            "B" => normalization,
            "CONJUNCTIVE" => mode,
            _ => throw new FormatException($"Unknown MATCH_BM25 option '{_current}'."),
        };
        _offset = text.Length - suffix.Length + assignment;
        Advance();
        return index;
    }

    /// <summary>Evaluates an option once inside a constant-only binding scope.</summary>
    /// <returns>Literal reader retaining the option value.</returns>
    private Func<T, object?> FullTextOption()
    {
        _constantDepth++;
        try
        {
            return new SqlLiteralReader<T>(Value()(default!)).Read;
        }
        finally
        {
            _constantDepth--;
        }
    }
}
