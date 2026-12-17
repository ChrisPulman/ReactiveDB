// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit scalar errors.</summary>
public sealed class SqlErrorTests
{
    /// <summary>Checks row-local errors, nulls and lazy branches.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Evaluate() => GroupingAssertions.CheckAsync(
        "SELECT ERROR(NULL), TRY(ERROR('bad')), CASE WHEN TRUE THEN 1 ELSE ERROR('bad') END, "
        + "IF(FALSE, ERROR('bad'), 1), COALESCE(1, ERROR('bad'))", [[null, null, 1, 1, 1]]);

    /// <summary>Evaluates errors only for selected rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowSelection() => GroupingAssertions.CheckAsync(
        "SELECT TRY(CASE WHEN i = 1 THEN ERROR('bad') ELSE i END) FROM range(2) t(i) ORDER BY i",
        [[0L], [null]]);

    /// <summary>Raises the supplied message only when selected.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectedError()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT ERROR('problem')",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>().WithMessage("problem");
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT CASE WHEN FALSE THEN 1 ELSE ERROR('problem') END",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>().WithMessage("problem");
    }

    /// <summary>Rejects incorrect argument counts.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ERROR()")]
    [Arguments("ERROR('a', 'b')")]
    public async Task InvalidArity(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
