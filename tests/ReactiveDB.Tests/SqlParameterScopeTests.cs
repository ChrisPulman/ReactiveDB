// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks nested execution context restoration and exceptional exits.</summary>
public class SqlParameterScopeTests
{
    /// <summary>Outer execution label.</summary>
    private const string Outer = "outer";

    /// <summary>Validates nested writes restore the enclosing binding and protect invalid indexes.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task NestedScopesAndFailures()
    {
        var template = SqlParameters.Prepare("SELECT ? AS value");
        var outer = template.Bind(Outer);
        var inner = template.Bind("inner");
        var executor = new ParameterExecutor(async () =>
        {
            await Assert.That(BoundSqlParameters.Resolve("$1")).IsEqualTo(Outer);
            _ = await inner.ExecuteAsync(new ParameterExecutor(static async () =>
            {
                await Assert.That(BoundSqlParameters.Resolve("$1")).IsEqualTo("inner");
                await Assert.That(static () => BoundSqlParameters.Resolve("$bad")).Throws<FormatException>();
                await Assert.That(static () => BoundSqlParameters.Resolve("$0")).Throws<FormatException>();
                await Assert.That(static () => BoundSqlParameters.Resolve("$2")).Throws<FormatException>();
                return 1;
            }));
            await Assert.That(BoundSqlParameters.Resolve("$1")).IsEqualTo(Outer);
            return 1;
        });
        await Assert.That(await outer.ExecuteAsync(executor)).IsEqualTo(1L);
        await Assert.That(static () => BoundSqlParameters.Resolve("$1")).Throws<FormatException>();
        await Assert.That(async () => await outer.ExecuteAsync(new ParameterExecutor(static () => ValueTask.FromException<long>(new FormatException("failed"))))).Throws<FormatException>();
        await Assert.That(static () => BoundSqlParameters.Resolve("$1")).Throws<FormatException>();
        var db = new Database();
        await Assert.That(async () => await SqlParameters.Prepare("SELECT missing FROM absent WHERE id = ?").Bind(1).Query(db.Current).ToArrayAsync()).Throws<KeyNotFoundException>();
        await Assert.That(static () => BoundSqlParameters.Resolve("$1")).Throws<FormatException>();
    }
}
