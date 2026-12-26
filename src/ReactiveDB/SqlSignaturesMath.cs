// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented numeric scalar signatures beyond the core catalog.</summary>
internal static class SqlSignaturesMath
{
    /// <summary>Double precision SQL type.</summary>
    private const string Floating = "DOUBLE";

    /// <summary>Polymorphic SQL type.</summary>
    private const string Any = "ANY";

    /// <summary>Numeric value parameter.</summary>
    private const string Value = "value:ANY";

    /// <summary>Left numeric parameter.</summary>
    private const string Left = "left:ANY";

    /// <summary>Right numeric parameter.</summary>
    private const string Right = "right:ANY";

    /// <summary>Registers numeric and transcendental signatures without duplicating core entries.</summary>
    /// <param name="registry">Function signature registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        registry.Scalar("sqrt cbrt exp ln log log10 log2 gamma lgamma asinh acosh atanh", Floating, Value);
        registry.Scalar("log", Floating, "base:ANY", Value);
        registry.Scalar("pow power atan2", Floating, Left, Right);
        registry.Scalar("pi", Floating);
        registry.Scalar("round trunc", Any, Value);
        registry.Scalar("round trunc round_even round_bankers roundbankers", Any, Value, "precision:INTEGER");
        registry.Scalar("even", Any, Value);
        foreach (var type in new[] { "TINYINT", "SMALLINT", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "HUGEINT", "UHUGEINT", "BIGNUM", "FLOAT" })
        {
            var result = UnaryResult("abs", type);
            registry.Scalar("abs ceil ceiling floor", result, $"value:{type}");
        }

        foreach (var type in new[] { "UHUGEINT", "BIGNUM" })
        {
            registry.Scalar("isfinite isinf isnan signbit", "BOOLEAN", $"value:{type}");
        }

        registry.Scalar("sign", "TINYINT", Value);
        registry.Scalar("add subtract multiply divide mod fdiv fmod", Any, Left, Right);
        registry.Scalar("factorial", Any, Value);
        registry.Scalar("binom", Any, "n:ANY", "k:ANY");
        registry.Scalar("gcd greatest_common_divisor lcm least_common_multiple", Any, Left, Right);
    }

    /// <summary>Matches the numeric carriers of absolute value and directional rounding.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="type">Argument type.</param>
    /// <returns>Catalog return type.</returns>
    internal static string UnaryResult(string name, string type) => type switch
    {
        "TINYINT" or "SMALLINT" or "UTINYINT" or "USMALLINT" or "UINTEGER" => Floating,
        "INTEGER" when name != "abs" => Floating,
        _ => type,
    };
}
