// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks complete permission statements and rejects unsupported trailing clauses.</summary>
public sealed class SqlSecurityGrammarTests
{
    /// <summary>Count of elements in a parsed pair.</summary>
    private const int PairCount = 2;

    /// <summary>Object lists preserve their target, recipients and delegation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task GrantListsAndQuotedNames()
    {
        var command = SqlSecurityStatement.TryParse("/* policy */ GRANT SELECT, UPDATE ON TABLE \"tenant data\".\"readings\" TO reader, \"report user\" WITH GRANT OPTION;")!;
        await Assert.That(command.Action).IsEqualTo(SqlSecurityAction.GrantPrivilege);
        await Assert.That(command.Privileges.Count).IsEqualTo(PairCount);
        await Assert.That(command.Privileges[1]).IsEqualTo(SqlPrivilege.Update);
        await Assert.That(command.ObjectName).IsEqualTo(SqlSchemaNames.Key("tenant data", "readings"));
        await Assert.That(command.Grantees[1]).IsEqualTo("report user");
        await Assert.That(command.GrantOption).IsTrue();
    }

    /// <summary>Delegation revocation retains explicit dependent grant behavior.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RevokeDelegationCascade()
    {
        var command = SqlSecurityStatement.TryParse("REVOKE GRANT OPTION FOR SELECT ON VIEW reports FROM reader CASCADE")!;
        await Assert.That(command.Action).IsEqualTo(SqlSecurityAction.RevokePrivilege);
        await Assert.That(command.GrantOptionOnly).IsTrue();
        await Assert.That(command.Cascade).IsTrue();
        await Assert.That(command.ObjectKind).IsEqualTo(SqlSecurityObjectKind.View);
    }

    /// <summary>Membership lists are distinct from object privileges.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MembershipLists()
    {
        var command = SqlSecurityStatement.TryParse("REVOKE analysts, readers FROM alice, bob RESTRICT")!;
        await Assert.That(command.Action).IsEqualTo(SqlSecurityAction.RevokeMembership);
        await Assert.That(command.Roles.Count).IsEqualTo(PairCount);
        await Assert.That(command.Grantees.Count).IsEqualTo(PairCount);
        await Assert.That(command.Cascade).IsFalse();
        await Assert.That(SqlSecurityStatement.TryParse("SELECT 1")).IsNull();
        await Assert.That(SqlSecurityStatement.TryParse(string.Empty)).IsNull();
    }

    /// <summary>Recognized statements must consume every token.</summary>
    /// <param name="sql">Incomplete or unsupported security statement.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CREATE ROLE")]
    [Arguments("CREATE ROLE x; DROP ROLE y")]
    [Arguments("GRANT SELECT ON TABLE readings TO")]
    [Arguments("GRANT SELECT ON TABLE readings TO reader WITH GRANT OPTION trailing")]
    [Arguments("GRANT readers TO alice WITH ADMIN OPTION")]
    [Arguments("REVOKE GRANT OPTION FOR readers FROM alice")]
    [Arguments("GRANT SELECT ON TABLE \"unterminated TO reader")]
    [Arguments("GRANT UNSUPPORTED ON TABLE readings TO reader")]
    [Arguments("GRANT SELECT ON INDEX readings TO reader")]
    [Arguments("GRANT SELECT ON \"TABLE\" readings TO reader")]
    [Arguments("GRANT SELECT ON TABLE \"\" TO reader")]
    [Arguments("CREATE ROLE 123")]
    [Arguments("CREATE ROLE 'reader'")]
    [Arguments("CREATE ROLE \"")]
    [Arguments("CREATE ROLE \"unterminated")]
    [Arguments("CREATE ROLE @reader")]
    [Arguments("GRANT SELECT ON")]
    [Arguments("GRANT SELECT ON TABLE readings reader")]
    [Arguments("GRANT SELECT ON TABLE readings TO reader WITH OPTION")]
    [Arguments("GRANT SELECT ON TABLE readings TO reader WITH GRANT")]
    [Arguments("REVOKE GRANT OPTION SELECT ON TABLE readings FROM reader")]
    public async Task MalformedSecurityIsRejected(string sql) =>
        await Assert.That(() => SqlSecurityStatement.TryParse(sql)).Throws<FormatException>();

    /// <summary>Each supported privilege and target category retains its parsed value.</summary>
    /// <param name="privilege">Privilege keyword.</param>
    /// <param name="kind">Object keyword.</param>
    /// <param name="expectedPrivilege">Expected privilege.</param>
    /// <param name="expectedKind">Expected object category.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CONNECT", "DATABASE", 0, 0)]
    [Arguments("USAGE", "SCHEMA", 1, 1)]
    [Arguments("INSERT", "TABLE", 3, 2)]
    [Arguments("DELETE", "VIEW", 5, 3)]
    [Arguments("EXECUTE", "FUNCTION", 6, 4)]
    [Arguments("EXECUTE", "MACRO", 6, 5)]
    [Arguments("USE", "DESTINATION", 7, 6)]
    public async Task SupportedPrivilegeTargets(string privilege, string kind, int expectedPrivilege, int expectedKind)
    {
        var command = SqlSecurityStatement.TryParse($"GRANT {privilege} ON {kind} _target TO _reader")!;
        await Assert.That(command.Privileges[0]).IsEqualTo((SqlPrivilege)expectedPrivilege);
        await Assert.That(command.ObjectKind).IsEqualTo((SqlSecurityObjectKind)expectedKind);
    }

    /// <summary>Unrelated SQL and quoted opening tokens do not become security commands.</summary>
    /// <param name="sql">Nonsecurity statement.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CREATE TABLE entries (id INTEGER)")]
    [Arguments("DROP TABLE entries")]
    [Arguments("\"GRANT\" reader TO guest")]
    [Arguments(";")]
    public async Task UnrelatedStatementsReturnNull(string sql) =>
        await Assert.That(SqlSecurityStatement.TryParse(sql)).IsNull();
}
