// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks UUID extraction signatures and execution.</summary>
public sealed class SignatureUuidTests
{
    /// <summary>Built-in UUID extractors advertise their argument and result types.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="result">Declared result type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("uuid_extract_version", "INTEGER")]
    [Arguments("uuid_extract_timestamp", "TIMESTAMPTZ")]
    public async Task CatalogReportsUuidSignature(string name, string result)
    {
        var database = new Database();
        var sql = $"SELECT function_type, return_type, array_to_string(parameter_types, ',') AS types FROM reactivedb_functions() WHERE function_name = '{name}'";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["function_type"]).IsEqualTo("scalar");
        await Assert.That(rows[0]["return_type"]).IsEqualTo(result);
        await Assert.That(rows[0]["types"]).IsEqualTo("UUID");
    }

    /// <summary>Both advertised functions evaluate typed UUID values and preserve nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UuidExtractorsExecute()
    {
        const int version = 7;
        const string sql = "SELECT uuid_extract_version('00000000-0000-7000-8000-000000000000'::UUID), "
            + "uuid_extract_timestamp('00000000-0000-7000-8000-000000000000'::UUID), "
            + "uuid_extract_version(NULL::UUID), uuid_extract_timestamp(NULL::UUID)";
        await GroupingAssertions.CheckAsync(sql, [[version, DateTimeOffset.UnixEpoch, null, null]]);
    }
}
