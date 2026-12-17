// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row-local tolerant expressions.</summary>
public sealed class TryExpressionTests
{
    /// <summary>Checks conversion failure and successful evaluation.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("TRY(CAST('bad' AS INTEGER))", null)]
    [Arguments("TRY(NULL)", null)]
    [Arguments("TRY('value')", "value")]
    public async Task Evaluate(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Checks binding validation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Arity() =>
        await Assert.That(static () => SqlTryExpression.Bind<int>("TRY", [])).Throws<FormatException>();

    /// <summary>Checks cancellation and resource exceptions propagate.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InfrastructureErrors()
    {
        var cancelled = SqlTryExpression.Bind<int>("TRY", [static _ => throw new OperationCanceledException()]);
        var exhausted = SqlTryExpression.Bind<int>("TRY", [static _ => throw new IOException()]);
        await Assert.That(() => cancelled!(0)).Throws<OperationCanceledException>();
        await Assert.That(() => exhausted!(0)).Throws<IOException>();
    }
}
