// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested map declarations and dynamic map fallbacks.</summary>
public sealed class CollectionNestedMapTests
{
    /// <summary>Nested value stored in a map.</summary>
    private const long StoredValue = 7;

    /// <summary>Value returned by a compatible switch default.</summary>
    private const long DefaultValue = 8;

    /// <summary>Fixture keys.</summary>
    private static readonly object?[] Keys = ["x"];

    /// <summary>Fixture values.</summary>
    private static readonly object?[] Values = [StoredValue];

    /// <summary>Retains nested value declarations through empty CTAS and actual lookups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedMap_EmptyAndPopulatedProjection()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (m MAP(VARCHAR, MAP(INTEGER, BIGINT)))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE result AS SELECT map_extract_value(m, 'x') AS v FROM source", token);
        var description = await db.Current.QuerySql("DESCRIBE result", token).SingleAsync();
        await Assert.That(description["column_type"]).IsEqualTo("MAP(INTEGER, BIGINT)");
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (MAP(['x'], [MAP([2], [CAST(7 AS BIGINT)])]))", token);
        var row = await db.Current.QuerySql("SELECT map_extract_value(map_extract_value(m, 'x'), 2) AS v FROM source", token).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(StoredValue);
    }

    /// <summary>Retains map children when entries are declared as a fixed-size array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapFromEntries_FixedArray_PreservesDeclaration()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (e STRUCT(k VARCHAR, v BIGINT)[2])", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE result AS SELECT map_from_entries(e) AS m FROM source", token);
        var description = await db.Current.QuerySql("DESCRIBE result", token).SingleAsync();
        await Assert.That(description["column_type"]).IsEqualTo("MAP(VARCHAR, BIGINT)");
        var row = await db.Current.QuerySql("SELECT map_extract_value(map_from_entries([struct_pack(k := 'x', v := CAST(7 AS BIGINT))]), 'x') AS v", token).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(StoredValue);
    }

    /// <summary>Does not mistake an array of maps for a scalar map declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapArrayOperand_UsesDynamicFallback()
    {
        var calls = 0;
        var input = SqlDeclaredReader<int>.Bind(
            _ =>
            {
                calls++;
                return null;
            },
            "MAP(INTEGER, VARCHAR)[]");
        var read = SqlMap.Bind("MAP_KEYS", [input])!;
        await Assert.That(SqlTypeInspection.Declaration(read)).IsNull();
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(read(0)).IsNull();
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>Only declares switch results when the default is compatible with the map values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Switch_CompatibleAndIncompatibleDefaults()
    {
        var map = SqlMap.Create(Keys, Values);
        var source = SqlDeclaredReader<int>.Bind(_ => map, "MAP(VARCHAR, BIGINT)");
        Func<int, object?> key = static _ => "missing";
        var compatible = SqlDeclaredReader<int>.Bind(static _ => DefaultValue, "BIGINT");
        var incompatible = SqlDeclaredReader<int>.Bind(static _ => "fallback", "VARCHAR");
        var typed = SqlMap.Bind("SWITCH", [key, source, compatible])!;
        var fallback = SqlMap.Bind("SWITCH", [key, source, incompatible])!;
        await Assert.That(SqlTypeInspection.Declaration(typed)).IsEqualTo("BIGINT");
        await Assert.That(typed(0)).IsEqualTo(DefaultValue);
        await Assert.That(SqlTypeInspection.Declaration(fallback)).IsNull();
        await Assert.That(fallback(0)).IsEqualTo("fallback");
    }
}
