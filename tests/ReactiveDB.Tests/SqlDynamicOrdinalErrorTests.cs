// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validation of row-dependent window function ordinals.</summary>
public sealed class SqlDynamicOrdinalErrorTests
{
    /// <summary>Rejects invalid bucket counts even when a preceding row has a valid count.</summary>
    /// <param name="invalidOrdinal">SQL literal for the invalid row's bucket count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("1.5")]
    [Arguments("NULL")]
    [Arguments("2147483648")]
    public async Task Ntile_InvalidRowDependentOrdinal_ThrowsFormatException(string invalidOrdinal)
    {
        var sql = $"SELECT NTILE(n) OVER (ORDER BY id) FROM (VALUES (1, 1), (2, {invalidOrdinal})) t(id, n)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects invalid positions even when a preceding row has a valid position.</summary>
    /// <param name="invalidOrdinal">SQL literal for the invalid row's position.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("1.5")]
    [Arguments("NULL")]
    [Arguments("2147483648")]
    public async Task NthValue_InvalidRowDependentOrdinal_ThrowsFormatException(string invalidOrdinal)
    {
        var sql = $"SELECT NTH_VALUE(id, n) OVER (ORDER BY id) FROM (VALUES (1, 1), (2, {invalidOrdinal})) t(id, n)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
