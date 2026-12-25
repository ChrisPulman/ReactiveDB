// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Tests finding names in stored SQL.</summary>
public sealed class SqlExpressionTests
{
    /// <summary>Verifies that names are found however they are written.</summary>
    /// <param name="sql">Stored SQL.</param>
    /// <param name="name">Exact name.</param>
    /// <param name="isFound">Whether the SQL uses the name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("SELECT id FROM \"a\"\"b\"", "a\"b", true)]
    [Arguments("SELECT id FROM `a``b`", "a`b", true)]
    [Arguments("SELECT id FROM [a]]b]", "a]b", true)]
    [Arguments("SELECT id FROM Orders", "orders", true)]
    [Arguments("SELECT 'orders' FROM other -- orders", "orders", false)]
    [Arguments("SELECT id FROM \"a\"\"b\"", "a", false)]
    public async Task FindsNames(string sql, string name, bool isFound)
    {
        await Assert.That(SqlExpression.Mentions(sql, name)).IsEqualTo(isFound);
        await Assert.That(SqlExpression.MentionsRelation(sql, null, name)).IsEqualTo(isFound);
    }
}
