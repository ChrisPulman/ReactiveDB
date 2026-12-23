// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE negative zero across literal writes and parameter execution.</summary>
public sealed class IeeeInsertTests
{
    /// <summary>Exact IEEE binary64 negative-zero bit pattern.</summary>
    private const long NegativeZeroBits = long.MinValue;

    /// <summary>Direct INSERT retains the sign of an exponent-form floating literal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DirectInsertPreservesNegativeExponentZero()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO ieee_values VALUES (-0e0)", CancellationToken.None);
        await VerifyAsync(database);
    }

    /// <summary>UPDATE preserves both direct literals and negated stored positive zero.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UpdatePreservesNegativeZero()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO ieee_values VALUES (0e0)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("UPDATE ieee_values SET value = -value", CancellationToken.None);
        await VerifyAsync(database);
        _ = await database.ExecuteSqlAsync("UPDATE ieee_values SET value = -0e0", CancellationToken.None);
        await VerifyAsync(database);
    }

    /// <summary>Typed parameter transport and unary negation preserve IEEE sign bits.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BoundParametersPreserveNegativeZero()
    {
        var database = await CreateAsync();
        var insert = SqlParameters.Prepare("INSERT INTO ieee_values VALUES (?)");
        var negativeZero = BitConverter.Int64BitsToDouble(NegativeZeroBits);
        _ = await insert.Bind(negativeZero).ExecuteAsync(database);
        await VerifyAsync(database);
        _ = await SqlParameters.Prepare("UPDATE ieee_values SET value = -?").Bind(0D).ExecuteAsync(database);
        await VerifyAsync(database);
    }

    /// <summary>Creates a single floating-point storage column.</summary>
    /// <returns>Fixture database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE ieee_values (value DOUBLE)", CancellationToken.None);
        return database;
    }

    /// <summary>Checks the stored CLR type and exact sign bit.</summary>
    /// <param name="database">Database containing one stored value.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(Database database)
    {
        var row = await database.Current.QuerySql("SELECT value FROM ieee_values", CancellationToken.None).SingleAsync();
        var value = (double)row["value"]!;
        await Assert.That(BitConverter.DoubleToInt64Bits(value)).IsEqualTo(NegativeZeroBits);
    }
}
