// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises application scalar span callbacks and their declarations through SQL.</summary>
public sealed class ApplicationScalarSpanTests
{
    /// <summary>Version of the fixture extension.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Checks mixed arguments and declaration isolation for four, five, and eight argument callbacks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SpanCallbacks_PreserveArgumentOrderAndImmutableDeclarations()
    {
        Type[] fourTypes = [typeof(int), typeof(string), typeof(bool), typeof(long)];
        Type[] fiveTypes = [typeof(int), typeof(string), typeof(bool), typeof(long), typeof(decimal)];
        Type[] eightTypes = [typeof(int), typeof(string), typeof(bool), typeof(long), typeof(decimal), typeof(double), typeof(int), typeof(string)];
        var four = ApplicationScalarFunction.Create("app_four", fourTypes, typeof(string), Format);
        var five = ApplicationScalarFunction.Create("app_five", fiveTypes, typeof(string), Format);
        var eight = ApplicationScalarFunction.Create("app_eight", eightTypes, typeof(string), Format);
        fourTypes[0] = typeof(string);
        fiveTypes[0] = typeof(string);
        eightTypes[0] = typeof(string);

        await AssertTypesAsync(four, [typeof(int), typeof(string), typeof(bool), typeof(long)]);
        await AssertTypesAsync(five, [typeof(int), typeof(string), typeof(bool), typeof(long), typeof(decimal)]);
        await AssertTypesAsync(eight, [typeof(int), typeof(string), typeof(bool), typeof(long), typeof(decimal), typeof(double), typeof(int), typeof(string)]);
        var database = new Database([new("spanfixture", BundleVersion, [four, five, eight])]);
        _ = await database.ExecuteSqlAsync("LOAD spanfixture", CancellationToken.None);
        const string sql = "SELECT app_four(7, 'a', TRUE, CAST(9 AS BIGINT)) AS four, "
            + "app_five(7, 'a', TRUE, CAST(9 AS BIGINT), CAST(10 AS DECIMAL(10,0))) AS five, "
            + "app_eight(1, 'b', FALSE, CAST(2 AS BIGINT), CAST(3 AS DECIMAL(10,0)), CAST(4 AS DOUBLE), 5, 'c') AS eight";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["four"]).IsEqualTo("7|a|True|9");
        await Assert.That(row["five"]).IsEqualTo("7|a|True|9|10");
        await Assert.That(row["eight"]).IsEqualTo("1|b|False|2|3|4|5|c");
    }

    /// <summary>Formats arguments in the order received by the callback.</summary>
    /// <param name="arguments">Declared scalar arguments.</param>
    /// <param name="cancellationToken">Query cancellation token.</param>
    /// <returns>The ordered argument values.</returns>
    private static object? Format(ReadOnlySpan<object?> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return string.Join("|", arguments.ToArray());
    }

    /// <summary>Checks declared types and rejects mutation through the exposed collection.</summary>
    /// <param name="function">Scalar function declaration.</param>
    /// <param name="expected">Expected types in argument order.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertTypesAsync(ApplicationScalarFunction function, Type[] expected)
    {
        await Assert.That(function.ReturnType).IsEqualTo(typeof(string));
        await Assert.That(function.ArgumentTypes.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(function.ArgumentTypes[index]).IsEqualTo(expected[index]);
        }

        await Assert.That(() => ((IList<Type>)function.ArgumentTypes)[0] = typeof(string)).Throws<NotSupportedException>();
        await Assert.That(function.ArgumentTypes[0]).IsEqualTo(typeof(int));
    }
}
