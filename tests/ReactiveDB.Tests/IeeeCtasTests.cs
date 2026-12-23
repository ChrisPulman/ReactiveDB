// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE function metadata before FLOAT input rows exist.</summary>
public sealed class IeeeCtasTests
{
    /// <summary>Computed result column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Creates a typed empty result then inserts computed rows through the same expression.</summary>
    /// <param name="expression">Expression on FLOAT columns.</param>
    /// <param name="declaration">Expected SQL declaration.</param>
    /// <param name="rendered">Expected scalar text.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("isfinite(v)", "BOOLEAN", "true")]
    [Arguments("isinf(v)", "BOOLEAN", "false")]
    [Arguments("isnan(v)", "BOOLEAN", "false")]
    [Arguments("signbit(v)", "BOOLEAN", "true")]
    [Arguments("-v", "REAL", "1.5")]
    [Arguments("abs(v)", "REAL", "1.5")]
    [Arguments("even(v)", "REAL", "-2.0")]
    [Arguments("nextafter(v,target)", "REAL", "-1.5")]
    public async Task EmptyCtasAndLaterInsertRetainType(string expression, string declaration, string rendered)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (v FLOAT, target FLOAT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE result AS SELECT {expression} AS value FROM source", CancellationToken.None);
        var schema = await db.Current.QuerySql("DESCRIBE result", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(declaration);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (-1.5, -1.5)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO result SELECT {expression} FROM source", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT value FROM result", CancellationToken.None).SingleAsync();
        if (declaration == "BOOLEAN")
        {
            await Assert.That(row[ValueColumn]).IsEqualTo((object)bool.Parse(rendered));
        }
        else
        {
            await Assert.That(row[ValueColumn]).IsTypeOf<float>();
            await Assert.That(row[ValueColumn]).IsEqualTo((object)float.Parse(rendered, System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
