// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that values keep their type, equality and scale when a query moves them to temporary storage.</summary>
public sealed class SqlSpillValueTypeTests
{
    /// <summary>Budget that forces the generated inputs to temporary storage.</summary>
    private const int Budget = 65_536;

    /// <summary>Rows with nested struct keys, including null fields and null keys.</summary>
    private const string Structs =
        "(SELECT i AS id, CASE WHEN i % 7 = 0 THEN NULL ELSE {'a': i % 5, 'b': {'c': CASE WHEN i % 3 = 0 THEN NULL ELSE 'x' END}} END AS k, REPEAT('n', 40) AS p FROM range(200) t(i))";

    /// <summary>Rows with timestamps that the CLR type cannot hold.</summary>
    private const string Nanoseconds =
        "(SELECT i AS id, CASE WHEN i % 2 = 0 THEN CAST('2024-01-01 00:00:00.123456789' AS TIMESTAMP_NS) ELSE CAST('2024-01-01 00:00:00.123456788' AS TIMESTAMP_NS) END AS k, "
        + "REPEAT('n', 40) AS p FROM range(200) t(i))";

    /// <summary>Rows with time values that carry an offset.</summary>
    private const string Offsets =
        "(SELECT i AS id, CASE WHEN i % 2 = 0 THEN CAST('12:34:56+02' AS TIMETZ) ELSE CAST('12:34:56-01:30' AS TIMETZ) END AS k, REPEAT('n', 40) AS p FROM range(200) t(i))";

    /// <summary>Spilled keys match, group and sort like resident keys.</summary>
    /// <param name="input">Input relation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Structs)]
    [Arguments(Nanoseconds)]
    [Arguments(Offsets)]
    public async Task SpilledKeysMatchResidentKeys(string input)
    {
        string[] queries =
        [
            $"SELECT a.id AS x, b.id AS y FROM (SELECT * FROM {input} q WHERE id < 9) a FULL JOIN {input} b ON a.k = b.k",
            $"SELECT a.id AS x FROM (SELECT * FROM {input} q WHERE id < 9) a ANTI JOIN {input} b ON a.k = b.k",
            $"SELECT k, COUNT(*) AS n, MIN(id) AS low FROM {input} a GROUP BY k",
            $"SELECT id, k FROM {input} a ORDER BY k, id",
            $"WITH RECURSIVE r(k, n) USING KEY (k) AS (SELECT k, id AS n FROM {input} a UNION SELECT k, n + 1000 FROM r WHERE n < 2000) SELECT * FROM r",
        ];
        foreach (var sql in queries)
        {
            await SqlSpillFixture.AssertEquivalentAsync(new(), sql, Budget, true);
        }
    }

    /// <summary>A keyed DECIMAL total of zero keeps its scale after its state is stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ZeroTotalsKeepTheirScale() => SqlSpillFixture.AssertEquivalentAsync(
        new(),
        "WITH RECURSIVE r(k, m, c, n, p) USING KEY (k, SUM(m), COUNT(c)) AS (SELECT i AS k, CAST(0 AS DECIMAL(10,2)) AS m, i AS c, 0 AS n, REPEAT('n', 40) AS p FROM range(300) t(i) "
            + "UNION ALL SELECT k, m, c, n + 1, p FROM r WHERE n < 2) SELECT k, CAST(m AS VARCHAR) AS m, c, n FROM r",
        Budget,
        true);

    /// <summary>Fixed-size arrays and lists return as distinct types, and invalid items are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArraysKeepTheirType()
    {
        const int itemsTag = 22;
        object?[] items = [1, null];
        var array = SqlSortEntryCodec.Encode(new(0, [], new SqlFixedArray(items)));
        await Assert.That(SqlSortEntryCodec.Decode(array).Payload).IsTypeOf<SqlFixedArray>();
        var list = SqlSortEntryCodec.Encode(new(0, [], Array.AsReadOnly(items)));
        await Assert.That(SqlSortEntryCodec.Decode(list).Payload).IsNotTypeOf<SqlFixedArray>();
        array[Array.LastIndexOf(array, (byte)itemsTag)] = 0;
        await Assert.That(() => SqlSortEntryCodec.Decode(array)).Throws<InvalidDataException>();
    }
}
