// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks the platform and version pragma command and relation forms.</summary>
public sealed class SqlPragmaIdentityTests
{
    /// <summary>The platform pragma exposes only the runtime identifier.</summary>
    /// <param name="sql">Command or table function form.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("PRAGMA platform")]
    [Arguments("/* platform */ PRAGMA /* runtime */ platform; -- current")]
    [Arguments("SELECT * FROM /* build */ pragma_platform()")]
    [Arguments("PRAGMA platform()")]
    [Arguments("SELECT * FROM pragma_platform()")]
    public async Task PlatformReportsRuntimeIdentifier(string sql)
    {
        var rows = await new Database().Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0].ContainsKey("platform")).IsTrue();
        await Assert.That(rows[0]["platform"]).IsEqualTo(RuntimeInformation.RuntimeIdentifier);
    }

    /// <summary>The version pragma exposes the same fields and values as the native version relation.</summary>
    /// <param name="sql">Command or table function form.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("PRAGMA version")]
    [Arguments("PRAGMA version()")]
    [Arguments("SELECT * FROM pragma_version()")]
    public async Task VersionMatchesNativeVersion(string sql)
    {
        var snapshot = new Database().Current;
        var expected = await snapshot.QuerySql("SELECT * FROM reactivedb_version()", default).ToArrayAsync();
        var actual = await snapshot.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(expected.Length).IsEqualTo(1);
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0].Count).IsEqualTo(expected[0].Count);
        foreach (var field in expected[0])
        {
            await Assert.That(actual[0].ContainsKey(field.Key)).IsTrue();
            await Assert.That(actual[0][field.Key]).IsEqualTo(field.Value);
        }
    }
}
