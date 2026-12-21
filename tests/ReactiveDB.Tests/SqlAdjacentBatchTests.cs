// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises adjacent string literals in atomic SQL batches.</summary>
public sealed class SqlAdjacentBatchTests
{
    /// <summary>Projected text column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Expected number of retained rows.</summary>
    private const int SingleRow = 1;

    /// <summary>Number of rows affected by the successful batch.</summary>
    private const long AffectedRows = 4L;

    /// <summary>Executes mutations containing multiline literals and protected batch delimiters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Mutations_AdjacentLiterals_PreserveTextAndStatementBoundaries()
    {
        const string script = """
            BEGIN;
            CREATE TABLE strings (id BIGINT PRIMARY KEY, value TEXT);
            INSERT INTO strings VALUES (1, 'it''s;'
                '--/*');
            INSERT INTO strings VALUES (2, 'remove'
                ';me');
            UPDATE strings SET value = 'kept;'
                '/*''--' WHERE value = 'it''s;'
                '--/*';
            DELETE FROM strings WHERE value = 'remove'
                ';me';
            COMMIT;
            """;
        var database = new Database();
        var affected = await database.ExecuteBatchAsync(script, CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT value FROM strings", CancellationToken.None).ToArrayAsync();

        await Assert.That(affected).IsEqualTo(AffectedRows);
        await Assert.That(rows.Length).IsEqualTo(SingleRow);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("kept;/*'--");
    }

    /// <summary>Rejects same-line adjacent literals without publishing earlier mutations.</summary>
    /// <param name="invalidValue">The invalid SQL expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'bad' 'value'")]
    [Arguments("'bad'/* gap */'value'")]
    public async Task Mutations_SameLineAdjacentLiterals_RollBackBatch(string invalidValue)
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE strings (id BIGINT PRIMARY KEY, value TEXT); INSERT INTO strings VALUES (1, 'original')", CancellationToken.None);
        var before = database.Current;
        var script = $"BEGIN; UPDATE strings SET value = 'changed' WHERE id = 1; INSERT INTO strings VALUES (2, {invalidValue}); COMMIT;";

        await Assert.That(async () => await database.ExecuteBatchAsync(script, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(ReferenceEquals(before, database.Current)).IsTrue();
        var rows = await database.Current.QuerySql("SELECT value FROM strings", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SingleRow);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("original");
    }
}
