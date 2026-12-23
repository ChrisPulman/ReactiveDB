// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds line interpolation, extraction, and location functions.</summary>
internal static class SqlSpatialRoutes
{
    /// <summary>Binds a supported route function.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="name">The function name.</param>
    /// <param name="args">The argument evaluators.</param>
    /// <returns>The evaluator, or null for an unknown name.</returns>
    /// <exception cref="ArgumentNullException">The name or argument list is null.</exception>
    /// <exception cref="FormatException">The argument list is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        var normalized = name.ToUpperInvariant();
        if (normalized is not ("ST_LINEINTERPOLATEPOINT" or "ST_LINESUBSTRING" or "ST_LINELOCATEPOINT"))
        {
            return null;
        }

        const int substringArity = 3;
        const int binaryArity = 2;
        var arity = normalized == "ST_LINESUBSTRING" ? substringArity : binaryArity;
        if (args.Count != arity || args.Exists(static argument => argument is null))
        {
            throw new FormatException($"{name} requires {arity} non-null argument evaluators.");
        }

        return row =>
        {
            var line = args[0](row);
            var second = args[1](row);
            var third = arity == substringArity ? args[2](row) : null;
            return line is null || second is null || (arity == substringArity && third is null)
                ? null
                : Evaluate(normalized, line, second, third);
        };
    }

    /// <summary>Evaluates non-null route operands.</summary>
    /// <param name="name">The normalized function name.</param>
    /// <param name="value">The line operand.</param>
    /// <param name="second">The fraction or point operand.</param>
    /// <param name="third">The optional end fraction.</param>
    /// <returns>The route function result.</returns>
    /// <exception cref="FormatException">An operand has an invalid type or fraction.</exception>
    private static object? Evaluate(string name, object value, object second, object? third)
    {
        if (value is not ManagedGeometry { Kind: GeometryKind.LineString } line)
        {
            throw new FormatException("Expected a line geometry.");
        }

        if (name == "ST_LINELOCATEPOINT")
        {
            return second is ManagedGeometry { Kind: GeometryKind.Point } point
                ? RouteLocation.Locate(line, point)
                : throw new FormatException("Expected a point geometry.");
        }

        var start = Fraction(second);
        if (name == "ST_LINEINTERPOLATEPOINT")
        {
            return RouteExtraction.Point(line, start);
        }

        var end = Fraction(third!);
        return start <= end
            ? RouteExtraction.Substring(line, start, end)
            : throw new FormatException("The start fraction must not exceed the end fraction.");
    }

    /// <summary>Validates a finite numeric fraction.</summary>
    /// <param name="value">The fraction operand.</param>
    /// <returns>A fraction between zero and one.</returns>
    /// <exception cref="FormatException">The operand is not a finite numeric fraction in range.</exception>
    private static double Fraction(object value)
    {
        if (Type.GetTypeCode(value.GetType()) is < TypeCode.SByte or > TypeCode.Decimal)
        {
            throw new FormatException("Expected a numeric fraction.");
        }

        var number = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
        return double.IsFinite(number) && number is >= 0 and <= 1
            ? number
            : throw new FormatException("Expected a finite fraction between zero and one.");
    }
}
