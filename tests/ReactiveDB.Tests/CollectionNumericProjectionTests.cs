// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric projection semantics when collection operands have different widths.</summary>
public sealed class CollectionNumericProjectionTests
{
    /// <summary>Exact decimal and wide list elements promote mixed quotients without truncation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MixedDecimalDivisors()
    {
        const double expected = 2.5;
        var database = new Database();
        const string sql = "SELECT list_extract([5], 1) // list_extract([2::DECIMAL(38,0)], 1) AS exact_result,"
            + " list_extract([5::HUGEINT], 1) // 2.0 AS wide_result,"
            + " list_extract([5], 1) // list_extract([0::DECIMAL(38,0)], 1) AS zero_result";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["exact_result"]).IsEqualTo(expected);
        await Assert.That(row["wide_result"]).IsEqualTo(expected);
        await Assert.That(row["zero_result"]).IsNull();
    }

    /// <summary>Checks mixed decimal and wide arithmetic for host-supplied values.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task HostNumericWidths()
    {
        const int numerator = 5;
        const int denominator = 2;
        const double quotient = 2.5;
        var exact = new ExactDecimal(denominator, 0);
        await Assert.That(SqlMath.Binary(numerator, exact, "/")).IsEqualTo(quotient);
        await Assert.That(SqlMath.Binary((Int128)numerator, (decimal)denominator, "/")).IsEqualTo(quotient);
        await Assert.That(SqlMath.Binary(numerator, exact, "//")).IsEqualTo(quotient);
        await Assert.That(SqlMath.Binary(numerator, default(ExactDecimal), "//")).IsNull();
        await Assert.That(SqlMath.Binary((Int128)numerator, (decimal)denominator, "//")).IsEqualTo(quotient);
    }

    /// <summary>Validates floating and exact results when the operator requires promotion.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MixedAddition()
    {
        const int left = 5;
        const int right = 2;
        const double total = left + right;
        var exact = new ExactDecimal(left, 0);
        await Assert.That(SqlMath.Binary(exact, (double)right, "+")).IsEqualTo(total);
        await Assert.That(SqlMath.Binary((double)right, exact, "+")).IsEqualTo(total);
        await Assert.That(SqlMath.Text(SqlMath.Binary((Int128)left, (decimal)right, "+"))).IsEqualTo("7");
        await Assert.That(SqlMath.Text(SqlMath.Binary(exact, right, "+"))).IsEqualTo("7");
    }

    /// <summary>Declared and runtime-inferred aggregate operands both produce list values.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UntypedAggregate()
    {
        var db = new Database();
        const string query = "SELECT list_extract(list(sin(i)),1) AS first_value, list_extract(list(ceil(i)),1) AS second_value FROM range(1) t(i)";
        var row = await db.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["first_value"]).IsEqualTo(0D);
        await Assert.That(row["second_value"]).IsEqualTo(0D);
    }
}
