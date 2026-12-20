// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks parameter type lists containing parenthesized decimal declarations.</summary>
public sealed class SqlPreparedDecimalParameterTests
{
    /// <summary>Projected decimal column.</summary>
    private const string Amount = "amount";

    /// <summary>Multiple declaration commas remain distinct from precision and scale separators.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MultipleTypedParameters()
    {
        const int expectedIdentifier = 7;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE amounts (DECIMAL(8,2), INTEGER, DECIMAL(6,3), VARCHAR) AS SELECT $1::VARCHAR AS amount, $2 AS id, $3::VARCHAR AS rate, $4 AS label", default);
        var row = await db.Current.QuerySql("EXECUTE amounts('12.345', '7', '0.1254', 'sensor')", default).SingleAsync();
        await Assert.That(row[Amount]).IsEqualTo("12.35");
        await Assert.That(row["id"]).IsEqualTo(expectedIdentifier);
        await Assert.That(row["rate"]).IsEqualTo("0.125");
        await Assert.That(row["label"]).IsEqualTo("sensor");
    }

    /// <summary>Null operands retain null semantics and repeated positional references share a conversion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullAndRepeatedParameters()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE nullable_amount (DECIMAL(8,2), DECIMAL(5,0)) AS SELECT $1 AS amount, $1 AS repeated, $2::VARCHAR AS units", default);
        var row = await db.Current.QuerySql("EXECUTE nullable_amount(NULL, '12.5')", default).SingleAsync();
        await Assert.That(row[Amount]).IsNull();
        await Assert.That(row["repeated"]).IsNull();
        await Assert.That(row["units"]).IsEqualTo("13");
        row = await db.Current.QuerySql("EXECUTE nullable_amount('1.25', NULL)", default).SingleAsync();
        await Assert.That(row[Amount]).IsEqualTo(row["repeated"]);
        await Assert.That(row["units"]).IsNull();
    }

    /// <summary>Rejects malformed or out-of-domain declarations before registering the statement.</summary>
    /// <param name="declaration">Invalid decimal parameter type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DECIMAL(0,0)")]
    [Arguments("DECIMAL(39,0)")]
    [Arguments("DECIMAL(4,5)")]
    [Arguments("DECIMAL(4,-1)")]
    [Arguments("DECIMAL(4,2,1)")]
    [Arguments("DECIMAL(4,2")]
    [Arguments("DECIMAL(nope,2)")]
    public async Task InvalidDeclaration(string declaration)
    {
        var db = new Database();
        await Assert.That(async () => await db.ExecuteSqlAsync($"PREPARE invalid_amount ({declaration}) AS SELECT $1 AS amount", default)).Throws<FormatException>();
    }

    /// <summary>Valid typed statements reject missing and extra invocation arguments.</summary>
    /// <param name="arguments">Incorrect invocation argument list.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("1")]
    [Arguments("1, 2, 3")]
    public async Task WrongArgumentCount(string arguments)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE counted (DECIMAL(8,2), INTEGER) AS SELECT $1 AS amount, $2 AS id", default);
        await Assert.That(async () => await db.Current.QuerySql($"EXECUTE counted({arguments})", default).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Type declaration count must match the positional parameter count.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeclarationCountMismatch()
    {
        var db = new Database();
        await Assert.That(async () => await db.ExecuteSqlAsync("PREPARE mismatch (DECIMAL(8,2)) AS SELECT $1, $2", default)).Throws<FormatException>();
    }
}
