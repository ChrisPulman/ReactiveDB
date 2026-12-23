// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar provider values and parameter binding with an actual in-memory SQLite database.</summary>
public sealed class RelationalScalarRealTests
{
    /// <summary>Parameterized scalar query.</summary>
    private const string Query = "SELECT @value";

    /// <summary>Scalar parameter name.</summary>
    private const string Parameter = "@value";

    /// <summary>Integer outside the exact binary floating-point integer range.</summary>
    private const long Integer = 9_007_199_254_740_993;

    /// <summary>Injection-shaped parameter remains literal data.</summary>
    private const string Text = "'); DROP TABLE sentinel;--";

    /// <summary>SQL null and no result rows remain distinct through the real provider scalar API.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndNoRowRemainDistinctAsync()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        var missing = await database.ExecuteScalarAsync(
            static command => command.CommandText = "SELECT 1 WHERE 0",
            null,
            CancellationToken.None);
        var sqlNull = await database.ExecuteScalarAsync(
            static command => command.CommandText = "SELECT NULL",
            null,
            CancellationToken.None);
        await Assert.That(missing.HasRow).IsFalse();
        await Assert.That(missing.IsNull).IsFalse();
        await Assert.That(missing.Value).IsNull();
        await Assert.That(sqlNull.HasRow).IsTrue();
        await Assert.That(sqlNull.IsNull).IsTrue();
        await Assert.That(sqlNull.Value).IsNull();
    }

    /// <summary>Parameters preserve text, exact integral values and binary payloads without SQL interpretation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParametersRetainProviderTypesAndCannotExecuteSqlAsync()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE sentinel(id INTEGER)");
        var database = LiveRealFixture.Database(anchor);
        var text = await database.ExecuteScalarAsync(
            static command => command.CommandText = Query,
            new Dictionary<string, object?> { [Parameter] = Text },
            CancellationToken.None);
        await Assert.That((string)text.Value!).IsEqualTo(Text);
        var integer = await database.ExecuteScalarAsync(
            static command => command.CommandText = Query,
            new Dictionary<string, object?> { [Parameter] = Integer },
            CancellationToken.None);
        await Assert.That((long)integer.Value!).IsEqualTo(Integer);
        byte[] bytes = [0, 1, byte.MaxValue];
        var blob = await database.ExecuteScalarAsync(
            static command => command.CommandText = Query,
            new Dictionary<string, object?> { [Parameter] = bytes },
            CancellationToken.None);
        await Assert.That((byte[])blob.Value!).IsEquivalentTo(bytes);
        var sentinel = await database.ExecuteScalarAsync(
            static command => command.CommandText = "SELECT COUNT(*) FROM sentinel",
            null,
            CancellationToken.None);
        await Assert.That((long)sentinel.Value!).IsEqualTo(0L);
    }

    /// <summary>The transaction-scoped API retains the real provider's raw scalar type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionScalarPreservesExactIntegerAsync()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await database.TransactionAsync(
            static async (session, token) =>
            {
                var result = await session.ExecuteScalarAsync(
                    static command => command.CommandText = Query,
                    new Dictionary<string, object?> { [Parameter] = Integer },
                    token);
                await Assert.That((long)result.Value!).IsEqualTo(Integer);
                await Assert.That(result.TryGet(out int _)).IsFalse();
            },
            CancellationToken.None);
    }
}
