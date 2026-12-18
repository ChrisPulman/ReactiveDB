// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reports SQL expression types while retaining declarations for null values.</summary>
internal static class SqlTypeInspection
{
    /// <summary>Binds the two SQL type inspection spellings.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Typed text reader or null for another function.</returns>
    /// <exception cref="FormatException">Incorrect argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "CAST_TO_TYPE")
        {
            return SqlCastToType.Bind(args);
        }

        if (name is not ("TYPEOF" or "PG_TYPEOF"))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Type inspection requires exactly one argument.");
        }

        var argument = args[0];
        var declaration = argument.Target is SqlLiteralReader<T> { Value: decimal number }
            ? DecimalLiteral(number)
            : SqlCastReader<T>.TypeOf(argument.Target);
        var lower = name == "PG_TYPEOF";
        if (declaration is not null)
        {
            var result = Format(declaration, lower);
            return SqlDeclaredReader<T>.Bind(_ => result, "VARCHAR");
        }

        return SqlDeclaredReader<T>.Bind(row => Format(Infer(argument(row)), lower), "VARCHAR");
    }

    /// <summary>Retains the precision represented by an uncast decimal literal.</summary>
    /// <param name="number">Literal value.</param>
    /// <returns>Decimal precision and scale.</returns>
    private static string DecimalLiteral(decimal number)
    {
        const int radix = 10;
        var width = 1;
        for (var integer = decimal.Truncate(decimal.Abs(number)); integer >= radix; integer = decimal.Truncate(integer / radix))
        {
            width++;
        }

        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL({width + number.Scale},{number.Scale})");
    }

    /// <summary>Determines a mapped value's SQL type without reflection.</summary>
    /// <param name="value">Mapped value.</param>
    /// <returns>SQL declaration.</returns>
    private static string Infer(object? value)
    {
        if (value is null)
        {
            return "NULL";
        }

        SqlInferredType type = default;
        type.Observe(value, 0);
        return type.Declaration();
    }

    /// <summary>Formats nested types using SQL inspection names.</summary>
    /// <param name="declaration">Validated SQL declaration.</param>
    /// <returns>Canonical name.</returns>
    private static string Canonical(string declaration)
    {
        if (declaration == "NULL")
        {
            return "\"NULL\"";
        }

        if (declaration.StartsWith("MAP(", StringComparison.OrdinalIgnoreCase))
        {
            var open = declaration.IndexOf('(');
            var end = SqlNesting.Close(declaration, open + 1);
            var children = SqlGrammar.Split(declaration[(open + 1)..end]);
            return $"MAP({Canonical(children[0])}, {Canonical(children[1])}){declaration[(end + 1)..]}";
        }

        if (declaration.StartsWith("STRUCT", StringComparison.OrdinalIgnoreCase))
        {
            var open = declaration.IndexOf('(');
            var end = SqlNesting.Close(declaration, open + 1);
            var fields = SqlGrammar.Split(declaration[(open + 1)..end]);
            for (var index = 0; index < fields.Length; index++)
            {
                var split = fields[index].AsSpan().IndexOfAny(" \t\r\n");
                fields[index] = $"{fields[index][..split]} {Canonical(fields[index][(split + 1)..].TrimStart())}";
            }

            return $"STRUCT({string.Join(", ", fields)}){declaration[(end + 1)..]}";
        }

        var type = SqlTypeInfo.Describe(declaration).Name!;
        var dimension = type.IndexOf('[');
        var scalar = dimension < 0 ? type : type[..dimension];
        return scalar == "REAL" ? $"FLOAT{(dimension < 0 ? string.Empty : type[dimension..])}" : type;
    }

    /// <summary>Canonicalizes aliases and applies the requested casing.</summary>
    /// <param name="declaration">Operand declaration.</param>
    /// <param name="lower">Whether lower case was requested.</param>
    /// <returns>SQL type name.</returns>
    private static string Format(string declaration, bool lower)
    {
        var canonical = Canonical(declaration);
        return lower ? canonical.ToLowerInvariant() : canonical;
    }
}
