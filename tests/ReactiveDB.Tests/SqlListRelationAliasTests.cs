// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of list relation and ordinality column names.</summary>
public sealed class SqlListRelationAliasTests
{
    /// <summary>Rejects excess or duplicate aliases and collisions with the generated ordinal column.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM unnest([1]) WITH ORDINALITY AS u(v,n,extra)")]
    [Arguments("SELECT * FROM unnest([1]) WITH ORDINALITY AS u(v,v)")]
    [Arguments("SELECT * FROM unnest([1]) WITH ORDINALITY AS u(v,V)")]
    [Arguments("SELECT * FROM (SELECT 1 AS Ordinality) WITH ORDINALITY t")]
    public async Task InvalidAliases(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
