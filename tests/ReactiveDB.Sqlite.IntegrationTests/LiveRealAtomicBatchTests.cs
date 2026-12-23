// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks database-owned batch atomicity with the SQLite provider.</summary>
public sealed class LiveRealAtomicBatchTests
{
    /// <summary>SQLite constraint violation error code.</summary>
    private const int ConstraintError = 19;

    /// <summary>Second inserted identifier.</summary>
    private const long Second = 2;

    /// <summary>Third inserted identifier.</summary>
    private const long Third = 3;

    /// <summary>Fourth attempted identifier.</summary>
    private const long Fourth = 4;

    /// <summary>Last row index after a successful retry.</summary>
    private const int LastRow = 2;

    /// <summary>Parameter name for an identifier.</summary>
    private const string IdParameter = "@id";

    /// <summary>Parameter name for the unique value.</summary>
    private const string CodeParameter = "@code";

    /// <summary>Identifier result column.</summary>
    private const string IdColumn = "id";

    /// <summary>Unique value result column.</summary>
    private const string CodeColumn = "code";

    /// <summary>Existing unique value.</summary>
    private const string Existing = "existing";

    /// <summary>First new unique value.</summary>
    private const string FirstNew = "new-a";

    /// <summary>Second new unique value.</summary>
    private const string SecondNew = "new-b";

    /// <summary>A uniqueness failure after successful executions rolls back the whole batch.</summary>
    /// <param name="existingConflict">Whether the conflict is with a preexisting row rather than the same batch.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UniqueFailureRollsBackEarlierRows(bool existingConflict)
    {
        const int attempted = 3;
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items(id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE); INSERT INTO items VALUES (1, 'existing')");
        var database = LiveRealFixture.Database(anchor);
        (long Id, string Code)[] input =
        [
            (Second, FirstNew),
            (Third, SecondNew),
            (Fourth, existingConflict ? Existing : FirstNew),
        ];
        var bound = 0;
        var failure = await Assert.That(async () => await database.ExecuteBatchAsync(
            Configure,
            input.ToAsyncEnumerable(),
            (parameters, row) =>
            {
                bound++;
                Bind(parameters, row);
            },
            CancellationToken.None)).Throws<SqliteException>();
        await Assert.That(failure!.SqliteErrorCode).IsEqualTo(ConstraintError);
        await Assert.That(bound).IsEqualTo(attempted);

        var rows = await ReadAsync(database);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][IdColumn]).IsEqualTo(1L);
        await Assert.That(rows[0][CodeColumn]).IsEqualTo(Existing);

        (long Id, string Code)[] retry = [(Second, FirstNew), (Third, SecondNew)];
        var executed = await database.ExecuteBatchAsync(Configure, retry.ToAsyncEnumerable(), Bind, CancellationToken.None);
        await Assert.That(executed).IsEqualTo((long)retry.Length);
        rows = await ReadAsync(database);
        await Assert.That(rows.Length).IsEqualTo(attempted);
        await Assert.That(rows[1][IdColumn]).IsEqualTo(Second);
        await Assert.That(rows[1][CodeColumn]).IsEqualTo(FirstNew);
        await Assert.That(rows[LastRow][IdColumn]).IsEqualTo(Third);
        await Assert.That(rows[LastRow][CodeColumn]).IsEqualTo(SecondNew);
    }

    /// <summary>Configures the command and reusable parameters.</summary>
    /// <param name="command">SQLite provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO items(id, code) VALUES (@id, @code)";
        var id = command.CreateParameter();
        id.ParameterName = IdParameter;
        _ = command.Parameters.Add(id);
        var code = command.CreateParameter();
        code.ParameterName = CodeParameter;
        _ = command.Parameters.Add(code);
    }

    /// <summary>Binds the current input row.</summary>
    /// <param name="parameters">Reusable provider parameters.</param>
    /// <param name="row">Values to insert.</param>
    private static void Bind(DbParameterCollection parameters, (long Id, string Code) row)
    {
        parameters[IdParameter].Value = row.Id;
        parameters[CodeParameter].Value = row.Code;
    }

    /// <summary>Reads committed rows in key order using a fresh provider connection.</summary>
    /// <param name="database">Live database.</param>
    /// <returns>Detached rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>[]> ReadAsync(RelationalDatabase database) =>
        database.QueryAsync(static command => command.CommandText = "SELECT id, code FROM items ORDER BY id", null, CancellationToken.None).ToArrayAsync();
}
