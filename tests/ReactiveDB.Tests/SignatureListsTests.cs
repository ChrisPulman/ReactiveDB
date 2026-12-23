// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies list signatures and corresponding scalar execution.</summary>
public sealed class SignatureListsTests
{
    /// <summary>Both supported array length arities are described.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArrayLengthSignaturesDescribeBothArities()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql(
            "SELECT return_type, list_count(parameter_types) AS arity FROM reactivedb_functions() WHERE function_name = 'array_length' ORDER BY arity",
            token).ToArrayAsync(token);
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["return_type"]).IsEqualTo("INTEGER");
        await Assert.That(rows[0]["arity"]).IsEqualTo(1);
        await Assert.That(rows[1]["return_type"]).IsEqualTo("INTEGER");
        const int binaryArity = 2;
        await Assert.That(rows[1]["arity"]).IsEqualTo(binaryArity);
    }

    /// <summary>Representative registered collection functions execute through SQL.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListFunctionsExecute()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql(
            "SELECT array_length([1, 2, 3]) AS size, list_has([1, 2, 3], 2) AS present, list_count(range(3)) AS generated",
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        const int expectedLength = 3;
        await Assert.That(rows[0]["size"]).IsEqualTo(expectedLength);
        await Assert.That((bool)rows[0]["present"]!).IsTrue();
        const int generatedCount = 3;
        await Assert.That(rows[0]["generated"]).IsEqualTo(generatedCount);
    }
}
