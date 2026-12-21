// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises sequence metadata without consuming sequence values.</summary>
public sealed class SqlNativeSequencesTests
{
    /// <summary>Current value field name.</summary>
    private const string LastValue = "last_value";

    /// <summary>Number of sequences.</summary>
    private const int SequenceCount = 2;

    /// <summary>Initial generated value.</summary>
    private const long StartValue = 10;

    /// <summary>Upper bound.</summary>
    private const long Maximum = 20;

    /// <summary>Sequence increment.</summary>
    private const long Increment = 2;

    /// <summary>Checks captured options, identifiers, current values, and snapshot isolation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CapturedSequenceMetadataDoesNotAdvance()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var empty = await db.Current.QuerySql("SELECT * FROM reactivedb_sequences()", token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE z START 10 INCREMENT 2 MINVALUE 1 MAXVALUE 20 CYCLE", token);
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE a INCREMENT -1", token);
        var snapshot = db.Current;
        var rows = await snapshot.QuerySql("SELECT * FROM reactivedb_sequences() ORDER BY sequence_name", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(SequenceCount);
        await Assert.That(rows[0]["sequence_name"]).IsEqualTo("a");
        await Assert.That(rows[0]["sequence_oid"]).IsEqualTo(0);
        await Assert.That(rows[1]["database_name"]).IsEqualTo("reactivedb");
        await Assert.That(rows[1]["database_oid"]).IsEqualTo(0);
        await Assert.That(rows[1]["schema_name"]).IsEqualTo("main");
        await Assert.That(rows[1]["schema_oid"]).IsEqualTo(0);
        await Assert.That(rows[1]["sequence_oid"]).IsEqualTo(1);
        await Assert.That(rows[1]["start_value"]).IsEqualTo(StartValue);
        await Assert.That(rows[1]["min_value"]).IsEqualTo(1L);
        await Assert.That(rows[1]["max_value"]).IsEqualTo(Maximum);
        await Assert.That(rows[1]["increment_by"]).IsEqualTo(Increment);
        await Assert.That((bool)rows[1]["cycle"]!).IsTrue();
        await Assert.That(rows[1][LastValue]).IsNull();
        await Assert.That(rows[1]["sql"]).IsEqualTo("CREATE SEQUENCE z START WITH 10 INCREMENT BY 2 MINVALUE 1 MAXVALUE 20 CYCLE");
        var next = await db.ExecuteReturningAsync("SELECT nextval('z') AS n", token);
        await Assert.That(next[0]["n"]).IsEqualTo(StartValue);
        var current = await db.Current.QuerySql("SELECT last_value FROM reactivedb_sequences() WHERE sequence_name = 'z'", token).ToArrayAsync(token);
        await Assert.That(current[0][LastValue]).IsEqualTo(StartValue);
        var previous = await snapshot.QuerySql("SELECT last_value FROM reactivedb_sequences() WHERE sequence_name = 'z'", token).ToArrayAsync(token);
        await Assert.That(previous[0][LastValue]).IsNull();
    }

    /// <summary>Checks cancellation during metadata retrieval.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancelledSequenceQueryThrows()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE s", CancellationToken.None);
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM reactivedb_sequences()", new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
    }
}
