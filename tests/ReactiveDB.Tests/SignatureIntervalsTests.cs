// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks interval and temporal text signatures against executable SQL.</summary>
public sealed class SignatureIntervalsTests
{
    /// <summary>Metadata advertises implemented constructors and both parsing format shapes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataMatchesRepresentativeExecution()
    {
        var db = new Database();
        var constructor = await db.Current.QuerySql(
            "SELECT return_type FROM reactivedb_functions() WHERE function_name = 'to_days'",
            CancellationToken.None).SingleAsync();
        await Assert.That(constructor["return_type"]).IsEqualTo("INTERVAL");
        var parser = await db.Current.QuerySql(
            "SELECT return_type FROM reactivedb_functions() WHERE function_name = 'try_strptime'",
            CancellationToken.None).ToArrayAsync();
        const int overloadCount = 2;
        await Assert.That(parser.Length).IsEqualTo(overloadCount);
        const string sql = "SELECT to_days(1) AS duration, strftime(DATE '2024-02-29','%Y-%m-%d') AS formatted,"
            + " strftime('%Y', DATE '2024-02-29') AS reversed,"
            + " strptime('2024-02-29',['%d/%m/%Y','%Y-%m-%d']) AS parsed, try_strptime('bad','%Y') AS missing";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["duration"]).IsEqualTo(new Interval(0, 1, 0));
        await Assert.That(row["formatted"]).IsEqualTo("2024-02-29");
        await Assert.That(row["reversed"]).IsEqualTo("2024");
        await Assert.That(row["parsed"]).IsEqualTo(DateTime.Parse("2024-02-29", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(row["missing"]).IsNull();
    }
}
