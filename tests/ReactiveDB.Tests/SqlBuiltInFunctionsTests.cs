// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies native function signatures through public SQL.</summary>
public sealed class SqlBuiltInFunctionsTests
{
    /// <summary>Native metadata functions describe themselves as tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataFunctionDescribesItsResultKind()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql(
            "SELECT function_type, return_type, internal FROM reactivedb_functions() WHERE function_name = 'reactivedb_tables'",
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["function_type"]).IsEqualTo("table");
        await Assert.That(rows[0]["return_type"]).IsEqualTo("TABLE");
        await Assert.That((bool)rows[0]["internal"]!).IsTrue();
    }

    /// <summary>Setting lookup advertises its concrete result type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SettingLookupHasTextSignature()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql(
            "SELECT return_type FROM reactivedb_functions() WHERE function_name = 'current_setting'",
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["return_type"]).IsEqualTo("VARCHAR");
    }
}
