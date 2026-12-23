// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented statistical aggregate signatures.</summary>
internal static class SqlSignaturesStatistics
{
    /// <summary>Polymorphic result or argument type.</summary>
    private const string Any = "ANY";

    /// <summary>Double precision result type.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Input observation parameter.</summary>
    private const string Input = "value:ANY";

    /// <summary>Scalar probability parameter.</summary>
    private const string Fraction = "fraction:DOUBLE";

    /// <summary>Signature token.</summary>
    private const string Dependent = "y:ANY";

    /// <summary>Signature token.</summary>
    private const string Reservoir = "reservoir_quantile";

    /// <summary>Signature token.</summary>
    private const string Fractions = "fractions:DOUBLE[]";

    /// <summary>Signature token.</summary>
    private const string AnyList = "ANY[]";

    /// <summary>Signature token.</summary>
    private const string Independent = "x:ANY";

    /// <summary>Registers supported names and arities.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        registry.Aggregate("var_pop variance_pop var_samp var_sample variance stddev_pop stddev_samp stddev sem skewness kurtosis kurtosis_pop entropy", DoubleType, Input);
        registry.Aggregate("median mad mode", Any, Input);
        registry.Aggregate("corr covar_pop covar_samp regr_avgx regr_avgy regr_sxx regr_syy regr_sxy regr_r2 regr_slope regr_intercept", DoubleType, Dependent, Independent);
        registry.Aggregate("regr_count", "UINTEGER", Dependent, Independent);
        registry.Aggregate("weighted_avg wavg", Any, Input, "weight:ANY");
        registry.Aggregate("quantile quantile_disc quantile_cont approx_quantile", Any, Input, Fraction);
        registry.Aggregate("quantile quantile_disc quantile_cont approx_quantile", AnyList, Input, Fractions);
        registry.Aggregate(Reservoir, Any, Input);
        registry.Aggregate(Reservoir, Any, Input, Fraction);
        registry.Aggregate(Reservoir, Any, Input, Fraction, "sample_size:INTEGER");
        registry.Aggregate(Reservoir, AnyList, Input, Fractions);
        registry.Aggregate(Reservoir, AnyList, Input, Fractions, "sample_size:INTEGER");
    }
}
