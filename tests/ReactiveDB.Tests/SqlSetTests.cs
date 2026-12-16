// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL set operations over database snapshots.</summary>
public sealed class SqlSetTests
{
    /// <summary>Left column name.</summary>
    private const string ValueName = "value";

    /// <summary>Second input identifier and projected value.</summary>
    private const int Two = 2;

    /// <summary>Third input identifier and projected value.</summary>
    private const int Three = 3;

    /// <summary>Fourth input identifier.</summary>
    private const int Four = 4;

    /// <summary>Fifth input identifier.</summary>
    private const int Five = 5;

    /// <summary>Checks distinct and multiset counts, including null equivalence.</summary>
    /// <param name="operation">SQL set operator and optional modifier.</param>
    /// <param name="ones">Expected occurrences of one.</param>
    /// <param name="nulls">Expected occurrences of null.</param>
    /// <param name="twos">Expected occurrences of two.</param>
    /// <param name="threes">Expected occurrences of three.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("UNION", 1, 1, 1, 1)]
    [Arguments("UNION ALL", Three, Three, Two, 1)]
    [Arguments("INTERSECT", 1, 1, 0, 0)]
    [Arguments("INTERSECT ALL", 1, 1, 0, 0)]
    [Arguments("EXCEPT", 0, 0, 0, 1)]
    [Arguments("EXCEPT ALL", 1, 1, 0, 1)]
    public async Task SetOperationsRespectMultiplicity(string operation, int ones, int nulls, int twos, int threes)
    {
        var snapshot = await PrepareAsync();
        var rows = await snapshot.QuerySql($"SELECT value FROM a {operation} SELECT other FROM b", CancellationToken.None).ToArrayAsync();
        var actualOnes = 0;
        var actualNulls = 0;
        var actualTwos = 0;
        var actualThrees = 0;
        foreach (var row in rows)
        {
            var value = row[ValueName];
            if (value is null)
            {
                actualNulls++;
            }
            else if (Equals(value, 1))
            {
                actualOnes++;
            }
            else if (Equals(value, Two))
            {
                actualTwos++;
            }
            else if (Equals(value, Three))
            {
                actualThrees++;
            }
        }

        await Assert.That(rows.Length).IsEqualTo(ones + nulls + twos + threes);
        await Assert.That(actualOnes).IsEqualTo(ones);
        await Assert.That(actualNulls).IsEqualTo(nulls);
        await Assert.That(actualTwos).IsEqualTo(twos);
        await Assert.That(actualThrees).IsEqualTo(threes);
    }

    /// <summary>Matches columns by position and preserves the first projection's names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SetOperationsMatchColumnsByPosition()
    {
        var snapshot = await PrepareAsync();
        var rows = await snapshot.QuerySql("SELECT value, id FROM a INTERSECT SELECT other, id FROM b", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ValueName]).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0].ContainsKey("other")).IsFalse();
    }

    /// <summary>Rejects set operands with different numbers of projected columns.</summary>
    /// <param name="operation">SQL set operator and optional modifier.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("UNION")]
    [Arguments("UNION ALL")]
    [Arguments("INTERSECT")]
    [Arguments("INTERSECT ALL")]
    [Arguments("EXCEPT")]
    [Arguments("EXCEPT ALL")]
    public async Task SetOperationsRejectDifferentArities(string operation)
    {
        var snapshot = await PrepareAsync();
        await Assert.That(() => snapshot.QuerySql($"SELECT value, id FROM a {operation} SELECT other FROM b", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Creates inputs with duplicate and null projections.</summary>
    /// <returns>The committed database snapshot.</returns>
    private static async Task<DatabaseSnapshot> PrepareAsync()
    {
        var database = new Database();
        var left = new TableDefinition<int, int>("a", static id => id)
            .WithColumn("id", static id => id)
            .WithColumn(ValueName, static id => id switch { <= Two => 1, <= Four => (int?)null, _ => Three });
        var right = new TableDefinition<int, int>("b", static id => id)
            .WithColumn("id", static id => id)
            .WithColumn("other", static id => id switch { 1 => 1, Two => (int?)null, _ => Two });
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(left).InsertAsync([1, Two, Three, Four, Five], token);
                _ = await transaction.Create(right).InsertAsync([1, Two, Three, Four], token);
            },
            CancellationToken.None);
        return database.Current;
    }
}
