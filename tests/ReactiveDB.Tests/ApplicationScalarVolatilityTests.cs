// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit application scalar volatility and strict SQL invocation.</summary>
public sealed class ApplicationScalarVolatilityTests
{
    /// <summary>Selected application bundle.</summary>
    private const string Bundle = "business";

    /// <summary>SQL activation statement.</summary>
    private const string LoadBundle = $"LOAD {Bundle}";

    /// <summary>Projected result column.</summary>
    private const string ResultColumn = "value";

    /// <summary>Bundle version used by the fixture.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Number of non-null callback invocations.</summary>
    private const int CallCount = 4;

    /// <summary>First doubled non-null value.</summary>
    private const int Doubled = 4;

    /// <summary>Strict immutable functions skip nulls while preserving per-row results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImmutableUnarySkipsNullArguments()
    {
        var calls = 0;
        var function = ApplicationScalarFunction.Create<int, int>(
            "app_double_it",
            value =>
            {
                calls++;
                return value + value;
            },
            ScalarVolatility.Immutable);
        var database = new Database([new ApplicationScalarExtension(Bundle, BundleVersion, [function])]);
        _ = await database.ExecuteSqlAsync(LoadBundle, CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT app_double_it(v) AS value FROM (VALUES (2),(2),(2),(2),(NULL)) t(v)", CancellationToken.None).ToArrayAsync();
        await Assert.That(calls).IsEqualTo(CallCount);
        await Assert.That(rows.Length).IsEqualTo(CallCount + 1);
        for (var index = 0; index < CallCount; index++)
        {
            await Assert.That(rows[index][ResultColumn]).IsEqualTo(Doubled);
        }

        await Assert.That(rows[CallCount][ResultColumn]).IsNull();
        await Assert.That(function.Volatility).IsEqualTo(ScalarVolatility.Immutable);
    }

    /// <summary>Volatile zero-argument callbacks execute afresh for every input row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VolatileZeroArgumentInvokesForEveryRow()
    {
        var calls = 0;
        var function = ApplicationScalarFunction.Create("app_next", () => ++calls, ScalarVolatility.Volatile);
        var database = new Database([new ApplicationScalarExtension(Bundle, BundleVersion, [function])]);
        _ = await database.ExecuteSqlAsync(LoadBundle, CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT app_next() AS value FROM (VALUES (1),(2),(3),(4)) t(v)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(CallCount);
        await Assert.That(calls).IsEqualTo(CallCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][ResultColumn]).IsEqualTo(index + 1);
        }

        await Assert.That(function.Volatility).IsEqualTo(ScalarVolatility.Volatile);
    }

    /// <summary>Stable registration retains the declared metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StableMetadataIsPreserved()
    {
        var function = ApplicationScalarFunction.Create<int, int>("app_stable", static value => value, ScalarVolatility.Stable);
        await Assert.That(function.Volatility).IsEqualTo(ScalarVolatility.Stable);
        var span = ApplicationScalarFunction.Create("app_text", [typeof(string)], typeof(string), static (args, _) => args[0], ScalarVolatility.Stable);
        await Assert.That(span.NullHandling).IsEqualTo(ScalarNullHandling.Strict);
        var db = new Database([new(Bundle, BundleVersion, [function, span])]);
        _ = await db.ExecuteSqlAsync(LoadBundle, CancellationToken.None);
        const string sql = "SELECT TRY(ABS(app_stable(-1))) AS n, app_text('app_stable(2)') AS label";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("app_stable(2)");
        await Assert.That(row["n"]).IsEqualTo(1);
    }
}
