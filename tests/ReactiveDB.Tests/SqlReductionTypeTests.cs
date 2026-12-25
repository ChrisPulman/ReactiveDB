// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reduction declarations independently of stored values.</summary>
public sealed class SqlReductionTypeTests
{
    /// <summary>SQL HUGEINT declaration.</summary>
    private const string Wide = "HUGEINT";

    /// <summary>SQL INTEGER declaration.</summary>
    private const string Ordinary = "INTEGER";

    /// <summary>SQL BIGINT declaration.</summary>
    private const string Big = "BIGINT";

    /// <summary>SQL DOUBLE declaration.</summary>
    private const string Floating = "DOUBLE";

    /// <summary>All supported numeric widths resolve sum and average consistently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericWidths()
    {
        await Assert.That(SqlReductionType.Resolve("SUM", "DECIMAL(7,2)[]")).IsNull();
        await Assert.That(SqlReductionType.Resolve("SUM", "NUMERIC(8,3)")).IsEqualTo("DECIMAL(38,3)");
        await Assert.That(SqlReductionType.Resolve("SUM", "INT")).IsEqualTo(Wide);
        string[] narrow = ["BOOLEAN", "TINYINT", "SMALLINT", Ordinary, Big, Wide, "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT"];
        foreach (var input in narrow)
        {
            await Assert.That(SqlReductionType.Resolve("SUM", input)).IsEqualTo(Wide);
            await Assert.That(SqlReductionType.Resolve("AVG", input)).IsEqualTo(Floating);
        }

        foreach (var input in new[] { "UHUGEINT", "BIGNUM" })
        {
            await Assert.That(SqlReductionType.Resolve("SUM", input)).IsEqualTo("BIGNUM");
            await Assert.That(SqlReductionType.Resolve("AVG", input)).IsEqualTo(Floating);
        }

        foreach (var input in new[] { "FLOAT", Floating })
        {
            await Assert.That(SqlReductionType.Resolve("SUM", input)).IsEqualTo(Floating);
        }

        await Assert.That(SqlReductionType.Resolve("SUM", "DECIMAL(9,2)")).IsEqualTo("DECIMAL(38,2)");
        await Assert.That(SqlReductionType.Resolve("SUM", "DECIMAL(38,0)")).IsEqualTo("DECIMAL(38,0)");
        await Assert.That(SqlReductionType.Resolve("AVG", "DECIMAL(38,38)")).IsEqualTo(Floating);
    }

    /// <summary>Statistics follow their actual result carriers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StatisticsAndUnknownInputs()
    {
        string[] operations =
        [
            "PRODUCT", "FSUM", "SUMKAHAN", "KAHAN_SUM", "FAVG", "GEOMEAN", "GEOMETRIC_MEAN", "SKEWNESS", "KURTOSIS", "KURTOSIS_POP",
            "VAR_POP", "VARIANCE_POP", "VAR_SAMP", "VAR_SAMPLE", "VARIANCE", "STDDEV_POP", "STDDEV_SAMP", "STDDEV", "SEM",
            "COVAR_POP", "COVAR_SAMP", "CORR", "REGR_AVGX", "REGR_AVGY", "REGR_SXX", "REGR_SYY",
            "REGR_SXY", "REGR_SLOPE", "REGR_INTERCEPT", "REGR_R2",
        ];
        foreach (var operation in operations)
        {
            await Assert.That(SqlReductionType.Resolve(operation, Ordinary)).IsEqualTo(Floating);
            var paired = operation.StartsWith("REGR_", StringComparison.Ordinal) || operation.StartsWith("COVAR_", StringComparison.Ordinal) || operation == "CORR";
            await Assert.That(SqlReductionType.Resolve(operation, null)).IsEqualTo(paired ? Floating : null);
        }

        await Assert.That(SqlReductionType.Resolve("APPROX_COUNT_DISTINCT", null)).IsEqualTo(Big);
        await Assert.That(SqlReductionType.Resolve("ENTROPY", null)).IsEqualTo(Floating);
        await Assert.That(SqlReductionType.Resolve("REGR_COUNT", Floating)).IsEqualTo("UINTEGER");
        await Assert.That(SqlReductionType.Resolve("COUNT", null)).IsEqualTo(Big);
        await Assert.That(SqlReductionType.Resolve("COUNT", "VARCHAR")).IsEqualTo(Big);
        await Assert.That(SqlReductionType.Resolve("SUM", "VARCHAR")).IsNull();
        await Assert.That(SqlReductionType.Resolve("AVG", null)).IsNull();
        await Assert.That(SqlReductionType.Resolve("SUM", "INTEGER[]")).IsNull();
        await Assert.That(SqlReductionType.Resolve("UNKNOWN", Ordinary)).IsNull();
    }
}
