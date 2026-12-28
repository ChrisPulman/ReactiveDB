// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Resolves reduction result declarations from known scalar input types.</summary>
internal static class SqlReductionType
{
    /// <summary>Signed wide integer declaration.</summary>
    private const string Wide = "HUGEINT";

    /// <summary>Floating result declaration.</summary>
    private const string Real = "DOUBLE";

    /// <summary>Decimal digits added by a median of deviations from a median.</summary>
    private const int DeviationDigits = 2;

    /// <summary>Result carriers independent of an inferred source expression.</summary>
    private static readonly FrozenDictionary<string, string> Fixed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["COUNT"] = "BIGINT",
        [SqlApproxDistinct.Name] = "BIGINT",
        [SqlEntropy.Name] = Real,
        ["REGR_COUNT"] = "UINTEGER",
        ["COVAR_POP"] = Real,
        ["COVAR_SAMP"] = Real,
        ["CORR"] = Real,
        ["REGR_AVGX"] = Real,
        ["REGR_AVGY"] = Real,
        ["REGR_SXX"] = Real,
        ["REGR_SYY"] = Real,
        ["REGR_SXY"] = Real,
        ["REGR_SLOPE"] = Real,
        ["REGR_INTERCEPT"] = Real,
        ["REGR_R2"] = Real,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Operations returning floating results for known numeric inputs.</summary>
    private static readonly FrozenSet<string> Floating = new[]
    {
        "PRODUCT", "FSUM", "SUMKAHAN", "KAHAN_SUM", "FAVG", "GEOMEAN", "GEOMETRIC_MEAN", "SKEWNESS", "KURTOSIS", "KURTOSIS_POP",
        "AVG", "VAR_POP", "VARIANCE_POP", "VAR_SAMP", "VAR_SAMPLE", "VARIANCE", "STDDEV_POP", "STDDEV_SAMP", "STDDEV", "SEM",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Declared inputs preserved by bitwise reductions.</summary>
    private static readonly FrozenSet<string> BitInputs = new[]
    {
        "TINYINT", "SMALLINT", "INTEGER", "BIGINT", Wide, "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "UHUGEINT", "BIGNUM", "BIT",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Sum result carriers for scalar numeric declarations.</summary>
    private static readonly FrozenDictionary<string, string> Sums = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["BOOLEAN"] = Wide,
        ["TINYINT"] = Wide,
        ["SMALLINT"] = Wide,
        ["INTEGER"] = Wide,
        ["BIGINT"] = Wide,
        [Wide] = Wide,
        ["UTINYINT"] = Wide,
        ["USMALLINT"] = Wide,
        ["UINTEGER"] = Wide,
        ["UBIGINT"] = Wide,
        ["UHUGEINT"] = "BIGNUM",
        ["BIGNUM"] = "BIGNUM",
        ["FLOAT"] = Real,
        ["REAL"] = Real,
        [Real] = Real,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gets the result type of a canonical uppercase reduction operation.</summary>
    /// <param name="operation">Canonical reduction operation.</param>
    /// <param name="input">Known input declaration, or null.</param>
    /// <returns>The known result declaration, or null for unsupported input or operation.</returns>
    internal static string? Resolve(string operation, string? input)
    {
        if (Fixed.TryGetValue(operation, out var result))
        {
            return result;
        }

        if (input is not null && SqlBitAggregate.Supports(operation))
        {
            return BitInputs.Contains(SqlCast.ScalarName(input)!) ? input : null;
        }

        if (input is null || (operation != "SUM" && !Floating.Contains(operation)))
        {
            return null;
        }

        var sum = Sum(input);
        return operation == "SUM" || sum is null ? sum : Real;
    }

    /// <summary>Resolves order statistics and samples, which are typed for projections only.</summary>
    /// <param name="operation">Normalized reduction.</param>
    /// <param name="input">Argument declaration.</param>
    /// <param name="quantile">Requested fractions, if any.</param>
    /// <returns>Result declaration, or null for an unknown argument or reduction.</returns>
    internal static string? Measured(string operation, string? input, SqlQuantile? quantile)
    {
        if (SqlOperatorType.Name(input) is not { } type)
        {
            return null;
        }

        return operation switch
        {
            "MEDIAN" => Middle(type, 1),
            "MAD" => SqlOperatorType.IsCalendar(type) || type == "TIME" ? SqlOperatorType.Interval : Middle(type, DeviationDigits),
            SqlBitStringAggregate.Name => "BIT",
            SqlTopK.Name => $"{type}[]",
            _ when SqlPairedStats.IsWeighted(operation) => Real,
            _ when SqlHistogram.Supports(operation) => $"MAP({type}, UBIGINT)",
            _ => quantile?.Declare(quantile.Interpolates ? Middle(type, quantile.Digits) : type),
        };
    }

    /// <summary>Resolves a value between two inputs.</summary>
    /// <param name="type">Input declaration.</param>
    /// <param name="digits">Decimal digits that the interpolation adds.</param>
    /// <returns>Result declaration.</returns>
    private static string Middle(string type, int digits)
    {
        if (type == "DATE")
        {
            return "TIMESTAMP";
        }

        if (SqlGetTypeMetadata.IsDecimal(type))
        {
            var input = SqlTypeInfo.Describe(type);
            var width = Math.Min(SqlExactDecimal.MaximumPrecision, input.Precision!.Value + digits);
            return string.Create(CultureInfo.InvariantCulture, $"DECIMAL({width},{Math.Min(width, input.Scale!.Value + digits)})");
        }

        return SqlIntegerMath.KnownInteger(type) || SqlFinite.IsFloating(type) ? Real : type;
    }

    /// <summary>Resolves the sum carrier of a scalar declaration.</summary>
    /// <param name="input">Declared input type.</param>
    /// <returns>The widened sum declaration or null.</returns>
    private static string? Sum(string input)
    {
        if (Sums.TryGetValue(input, out var direct))
        {
            return direct;
        }

        if (input.StartsWith("DECIMAL", StringComparison.OrdinalIgnoreCase) || input.StartsWith("NUMERIC", StringComparison.OrdinalIgnoreCase))
        {
            var declaration = SqlTypeInfo.Describe(input);
            return declaration.Scale is { } scale ? string.Create(CultureInfo.InvariantCulture, $"DECIMAL(38,{scale})") : null;
        }

        return SqlCast.ScalarName(input) is { } name ? Sums.GetValueOrDefault(name) : null;
    }
}
