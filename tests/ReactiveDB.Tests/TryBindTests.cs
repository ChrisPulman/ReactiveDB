// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates tolerant binding restrictions.</summary>
public sealed class TryBindTests
{
    /// <summary>Rejects nested volatile readers.</summary>
    /// <param name="expression">Expression to bind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("TRY(RANDOM())")]
    [Arguments("TRY(LOWER(UUID()))")]
    [Arguments("TRY(list_transform([1], lambda x: UUID()))")]
    [Arguments("TRY(NEXTVAL('counter'))")]
    [Arguments("TRY(CURRVAL('counter'))")]
    [Arguments("TRY(UUIDV4())")]
    [Arguments("TRY(UUIDV7())")]
    [Arguments("TRY(GEN_RANDOM_UUID())")]
    [Arguments("TRY((SELECT 1))")]
    [Arguments("TRY($0$)")]
    [Arguments("TRY($a$)")]
    [Arguments("TRY($ab)")]
    [Arguments("TRY(TRY(RANDOM()))")]
    public async Task Reject(string expression) =>
        await Assert.That(() => new SqlExpression<int>(expression, []).Bind()).Throws<FormatException>();

    /// <summary>Rejects public SQL scalar subqueries.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PublicSubquery() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT TRY((SELECT 1)) AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Rejects volatile calls through public SQL.</summary>
    /// <param name="expression">Nested scalar expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("TRY(LOWER(UUID()))")]
    [Arguments("TRY(list_transform([1], lambda x: UUID()))")]
    [Arguments("TRY(RANDOM())")]
    [Arguments("TRY(COALESCE(NULL, TRY(UUID())))")]
    public async Task PublicVolatile(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Preserves deterministic lambda evaluation in tolerant expressions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeterministicLambda()
    {
        var row = await new Database().Current.QuerySql("SELECT TRY(list_transform([1], lambda x: x + 1))[1] AS result", CancellationToken.None).SingleAsync();
        const int expected = 2;
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Accepts literal function names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Literal()
    {
        var read = new SqlExpression<int>("TRY('RANDOM() UUID() NEXTVAL(''x'') SELECT')", []).Bind();
        await Assert.That(read(0)).IsEqualTo("RANDOM() UUID() NEXTVAL('x') SELECT");
    }
}
