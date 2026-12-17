// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Double precision logarithms, roots, and powers.</summary>
internal static class SqlLogarithms
{
    /// <summary>Unused unary second operand.</summary>
    private static readonly object One = 1;

    /// <summary>Recognized function names.</summary>
    private static readonly HashSet<string> Names = ["LOG", "LOG2", "LOG10", "LN", "SQRT", "CBRT", "EXP", "POW", "POWER", "GAMMA", "LGAMMA"];

    /// <summary>Double precision operations.</summary>
    private static readonly Dictionary<string, Func<double, double, double>> Operations = new(StringComparer.Ordinal)
    {
        ["LOG"] = static (x, y) => Math.Log10(y) / Math.Log10(x),
        ["LOG2"] = static (x, _) => Math.Log2(x),
        ["LOG10"] = static (x, _) => Math.Log10(x),
        ["LN"] = static (x, _) => Math.Log(x),
        ["SQRT"] = static (x, _) => Math.Sqrt(x),
        ["CBRT"] = static (x, _) => Math.Cbrt(x),
        ["EXP"] = static (x, _) => Math.Exp(x),
        ["POW"] = Math.Pow,
        ["POWER"] = Math.Pow,
        ["GAMMA"] = static (x, _) => SqlGamma.Value(x),
        ["LGAMMA"] = static (x, _) => SqlGamma.LogAbsolute(x),
    };

    /// <summary>Real domain checks.</summary>
    private static readonly Dictionary<string, Func<double, double, bool>> Domains = new(StringComparer.Ordinal)
    {
        ["LOG"] = static (x, y) => x <= 0 || x.CompareTo(1D) == 0 || y <= 0,
        ["LOG2"] = static (x, _) => x <= 0,
        ["LOG10"] = static (x, _) => x <= 0,
        ["LN"] = static (x, _) => x <= 0,
        ["SQRT"] = static (x, _) => x < 0,
        ["CBRT"] = static (_, _) => false,
        ["EXP"] = static (_, _) => false,
        ["POW"] = static (x, y) => x == 0 && y < 0,
        ["GAMMA"] = static (_, _) => false,
        ["LGAMMA"] = static (_, _) => false,
        ["POWER"] = static (x, y) => x == 0 && y < 0,
    };

    /// <summary>Binds mathematical scalar functions.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>Bound reader or null.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (!Names.Contains(name))
        {
            return null;
        }

        const int binaryCount = 2;
        var binary = name is "POW" or "POWER" || (name == "LOG" && args.Count == binaryCount);
        if (args.Count != (binary ? binaryCount : 1))
        {
            throw new FormatException($"Invalid argument count for {name}.");
        }

        var key = name == "LOG" && !binary ? "LOG10" : name;
        var operation = Operations[key];
        var domain = Domains[key];
        return row => Evaluate(operation, domain, args[0](row), binary ? args[1](row) : One);
    }

    /// <summary>Evaluates with null propagation and numeric conversion.</summary>
    /// <param name="operation">Operation.</param>
    /// <param name="domain">Domain check.</param>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand, or one.</param>
    /// <returns>Double precision result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Invalid real domain.</exception>
    private static double? Evaluate(Func<double, double, double> operation, Func<double, double, bool> domain, object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        var x = Number(left);
        var y = ReferenceEquals(right, One) ? 1D : Number(right);
        Validate(domain, x, y);
        var result = operation(x, y);

        return result;
    }

    /// <summary>Checks real input domains.</summary>
    /// <param name="domain">Domain check.</param>
    /// <param name="x">First operand.</param>
    /// <param name="y">Second operand.</param>
    /// <exception cref="ArgumentOutOfRangeException">Invalid domain.</exception>
    private static void Validate(Func<double, double, bool> domain, double x, double y)
    {
        var invalid = domain(x, y);
        if (invalid)
        {
            throw new ArgumentOutOfRangeException(nameof(x), "Operand is outside the real domain.");
        }
    }

    /// <summary>Converts numeric operands to double precision.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Number.</returns>
    /// <exception cref="FormatException">Operand is not numeric.</exception>
    private static double Number(object value)
    {
        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("Mathematical functions require numeric operands.");
        }

        return value is Int128 wide ? (double)wide : Convert.ToDouble(value, CultureInfo.InvariantCulture);
    }
}
