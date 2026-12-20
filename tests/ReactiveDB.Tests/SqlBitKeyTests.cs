// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical bit lengths throughout SQL key operations.</summary>
public sealed class SqlBitKeyTests
{
    /// <summary>Checks distinct lengths with identical packed bytes and duplicate rejection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PrimaryKeys()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE bits (id BIT PRIMARY KEY, label VARCHAR)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO bits VALUES (CAST('1' AS BIT),'short'), (CAST('10' AS BIT),'medium'), (CAST('10000000' AS BIT),'byte')", token);
        foreach (var pair in new[] { (Bits: "1", Label: "short"), (Bits: "10", Label: "medium"), (Bits: "10000000", Label: "byte") })
        {
            var row = await database.Current.QuerySql($"SELECT id, label FROM bits WHERE id = CAST('{pair.Bits}' AS BIT)", token).SingleAsync();
            await Assert.That(row["id"]).IsEqualTo(BitString.Parse(pair.Bits));
            await Assert.That(row["label"]).IsEqualTo(pair.Label);
        }

        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO bits VALUES (CAST('10' AS BIT),'duplicate')", token)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks indexed equality and joins preserve logical lengths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IndexAndJoin()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE bits (id BIT PRIMARY KEY, value BIT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO bits VALUES (CAST('1' AS BIT),CAST('10' AS BIT)), (CAST('10' AS BIT),CAST('1' AS BIT))", token);
        _ = await database.ExecuteSqlAsync("CREATE INDEX bit_values ON bits(value)", token);
        var indexed = await database.Current.QuerySql("SELECT id FROM bits WHERE value = CAST('1' AS BIT)", token).SingleAsync();
        await Assert.That(indexed["id"]).IsEqualTo(BitString.Parse("10"));
        var joined = await database.Current.QuerySql("SELECT a.id AS left_id, b.id AS right_id FROM bits a JOIN bits b ON a.value = b.id WHERE a.id = CAST('1' AS BIT)", token).SingleAsync();
        await Assert.That(joined["left_id"]).IsEqualTo(BitString.Parse("1"));
        await Assert.That(joined["right_id"]).IsEqualTo(BitString.Parse("10"));
    }

    /// <summary>Checks a failed transaction restores keys and index contents.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Rollback()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE bits (id BIT PRIMARY KEY, value BIT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO bits VALUES (CAST('1' AS BIT),CAST('10' AS BIT))", token);
        _ = await database.ExecuteSqlAsync("CREATE INDEX bit_values ON bits(value)", token);
        await Assert.That(async () => await database.WriteAsync(
            static async (transaction, cancellationToken) =>
            {
                _ = await transaction.ExecuteSqlAsync("DELETE FROM bits WHERE id = CAST('1' AS BIT)", cancellationToken);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO bits VALUES (CAST('10' AS BIT),CAST('1' AS BIT))", cancellationToken);
                throw new InvalidOperationException("Abort staged bit changes.");
            },
            token)).Throws<InvalidOperationException>();
        var restored = await database.Current.QuerySql("SELECT id FROM bits WHERE value = CAST('10' AS BIT)", token).SingleAsync();
        await Assert.That(restored["id"]).IsEqualTo(BitString.Parse("1"));
        var absent = await database.Current.QuerySql("SELECT id FROM bits WHERE id = CAST('10' AS BIT)", token).ToArrayAsync();
        await Assert.That(absent).IsEmpty();
    }
}
