// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks immutable authorization catalog lifecycle transitions.</summary>
public sealed class SqlSecurityCatalogLifecycleTests
{
    /// <summary>Direct recipient of grants.</summary>
    private const string Reader = "reader";

    /// <summary>Recipient of inherited and delegated grants.</summary>
    private const string Guest = "guest";

    /// <summary>Primary grant target.</summary>
    private const string Entries = "entries";

    /// <summary>Owner view used for dependency checks.</summary>
    private const string Published = "published";

    /// <summary>Creates the direct grantee.</summary>
    private const string CreateReader = "CREATE ROLE reader";

    /// <summary>Creates the delegated grantee.</summary>
    private const string CreateGuest = "CREATE ROLE guest";

    /// <summary>Attempts to remove the direct grantee.</summary>
    private const string DropReader = "DROP ROLE reader";

    /// <summary>Attempts to remove the delegated grantee.</summary>
    private const string DropGuest = "DROP ROLE guest";

    /// <summary>Delegates read access to the guest.</summary>
    private const string GrantGuest = "GRANT SELECT ON TABLE entries TO guest";

    /// <summary>Search path pinned to the default schema.</summary>
    private static readonly string[] MainPath = ["main"];

    /// <summary>Unrelated objects retain their grants when another object is renamed or removed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RenameAndRemovePreserveUnrelatedGrants()
    {
        var catalog = Apply(SqlSecurityCatalog.Empty, CreateReader);
        await Assert.That(catalog.Allows(SqlSecurityCatalog.Owner, SqlSecurityObjectKind.Table, "ungranted", SqlPrivilege.Select)).IsTrue();
        catalog = Apply(catalog, "GRANT SELECT ON TABLE entries TO reader", Entries);
        catalog = Apply(catalog, "GRANT UPDATE ON TABLE other TO reader", "other");
        var identity = catalog.Identity(SqlSecurityObjectKind.Table, Entries);
        const string renamedTable = "renamed";
        await Assert.That(catalog.Rename(SqlSecurityObjectKind.Table, "missing", "unused")).IsEqualTo(catalog);
        await Assert.That(catalog.Remove(SqlSecurityObjectKind.View, Entries)).IsEqualTo(catalog);
        var renamed = catalog.Rename(SqlSecurityObjectKind.Table, Entries, renamedTable);
        await Assert.That(renamed.Identity(SqlSecurityObjectKind.Table, renamedTable)).IsEqualTo(identity);
        await Assert.That(renamed.Allows(Reader, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsFalse();
        var removed = renamed.Remove(SqlSecurityObjectKind.Table, renamedTable);
        await Assert.That(removed.Allows(Reader, SqlSecurityObjectKind.Table, renamedTable, SqlPrivilege.Select)).IsFalse();
        await Assert.That(removed.Allows(Reader, SqlSecurityObjectKind.Table, "other", SqlPrivilege.Update)).IsTrue();
    }

    /// <summary>Owner views prevent removing the last role until their authorization is removed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OwnerViewLifecycleProtectsLastRole()
    {
        await Assert.That(static () => SqlSecurityCatalog.Empty.WithOwnerView(Published, MainPath)).Throws<InvalidOperationException>();
        var catalog = Apply(SqlSecurityCatalog.Empty, CreateReader).WithOwnerView(Published, MainPath);
        await Assert.That(catalog.WithoutOwnerView("missing")).IsEqualTo(catalog);
        await Assert.That(() => Apply(catalog, DropReader)).Throws<InvalidOperationException>();
        catalog = catalog.WithoutOwnerView(Published);
        await Assert.That(catalog.IsOwnerView(Published)).IsFalse();
        await Assert.That(Apply(catalog, DropReader).IsEmpty).IsTrue();
    }

    /// <summary>Membership dependencies apply to both ends of an edge and duplicate edges are harmless.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MembershipDependenciesAndDuplicateEdges()
    {
        var catalog = Apply(Apply(SqlSecurityCatalog.Empty, CreateReader), CreateGuest);
        catalog = Apply(catalog, "CREATE ROLE observer");
        catalog = Apply(catalog, "GRANT reader TO observer");
        catalog = Apply(catalog, "GRANT guest TO observer");
        catalog = Apply(catalog, "GRANT reader TO guest");
        catalog = Apply(catalog, "GRANT reader TO guest");
        await Assert.That(() => Apply(catalog, DropReader)).Throws<InvalidOperationException>();
        await Assert.That(() => Apply(catalog, DropGuest)).Throws<InvalidOperationException>();
        await Assert.That(() => Apply(catalog, "GRANT guest TO reader")).Throws<InvalidOperationException>();
        catalog = Apply(catalog, "REVOKE reader FROM guest");
        await Assert.That(() => Apply(catalog, DropReader)).Throws<InvalidOperationException>();
        catalog = Apply(catalog, "REVOKE reader FROM observer");
        catalog = Apply(catalog, "REVOKE guest FROM observer");
        await Assert.That(Apply(Apply(Apply(catalog, DropReader), DropGuest), "DROP ROLE observer").IsEmpty).IsTrue();
    }

    /// <summary>Grant option upgrades, downgrades and absent revocations retain ordinary access correctly.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task GrantOptionChangesPreserveOrdinaryAccess()
    {
        var catalog = Apply(Apply(SqlSecurityCatalog.Empty, CreateReader), CreateGuest);
        const string grantReader = "GRANT SELECT ON TABLE entries TO reader";
        catalog = Apply(catalog, grantReader, Entries);
        catalog = Apply(catalog, "GRANT SELECT ON TABLE entries TO reader WITH GRANT OPTION", Entries);
        catalog = Apply(catalog, grantReader, Entries);
        catalog = Apply(catalog, GrantGuest, Entries, Reader);
        await Assert.That(() => Apply(catalog, DropReader)).Throws<InvalidOperationException>();
        await Assert.That(() => Apply(catalog, "REVOKE GRANT OPTION FOR SELECT ON TABLE entries FROM reader", Entries)).Throws<InvalidOperationException>();
        catalog = Apply(catalog, "REVOKE GRANT OPTION FOR SELECT ON TABLE entries FROM reader CASCADE", Entries);
        await Assert.That(catalog.Allows(Reader, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsTrue();
        await Assert.That(catalog.Allows(Guest, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsFalse();
        await Assert.That(() => Apply(catalog, GrantGuest, Entries, Reader)).Throws<UnauthorizedAccessException>();
        catalog = Apply(catalog, "REVOKE UPDATE ON TABLE entries FROM guest", Entries);
        catalog = Apply(catalog, "REVOKE SELECT ON TABLE entries FROM reader", Entries);
        await Assert.That(catalog.Allows(Reader, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsFalse();
    }

    /// <summary>Role administration requires the owner and rejects duplicate or unknown identities.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RoleAdministrationRejectsInvalidIdentities()
    {
        var catalog = Apply(SqlSecurityCatalog.Empty, CreateReader);
        await Assert.That(() => Apply(catalog, "CREATE ROLE LOCAL_OWNER")).Throws<InvalidOperationException>();
        await Assert.That(() => Apply(catalog, "CREATE ROLE READER")).Throws<InvalidOperationException>();
        await Assert.That(() => Apply(catalog, "DROP ROLE missing")).Throws<UnauthorizedAccessException>();
        await Assert.That(() => Apply(catalog, CreateGuest, principal: Reader)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => Apply(catalog, "GRANT reader TO missing")).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Recovery requires all privileges on the same object to share a stable identity.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RecoveryRejectsConflictingObjectIdentities()
    {
        const string payload = """[1,["reader"],[],[["local_owner","reader",2,"entries","01234567-89ab-cdef-0123-456789abcdef",2,false],["local_owner","reader",2,"entries","11234567-89ab-cdef-0123-456789abcdef",4,false]],[]]""";
        using var document = JsonDocument.Parse(payload);
        await Assert.That(() => SqlSecurityCatalog.Read(document.RootElement)).Throws<InvalidDataException>();
    }

    /// <summary>Replays delegated grants ahead of their supporting grants and preserves their grantor dependency.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RecoveryPreservesGrantorDependencyRegardlessOfRecordOrder()
    {
        const string payload = """[1,["reader","guest"],[],[["reader","guest",2,"entries","01234567-89ab-cdef-0123-456789abcdef",2,false],["local_owner","reader",2,"entries","01234567-89ab-cdef-0123-456789abcdef",2,true]],[]]""";
        using var document = JsonDocument.Parse(payload);
        var catalog = SqlSecurityCatalog.Read(document.RootElement);
        await Assert.That(catalog.Allows(Guest, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsTrue();
        await Assert.That(() => Apply(catalog, DropReader)).Throws<InvalidOperationException>();
    }

    /// <summary>Serialization preserves delegated grants, repeated object identities and sorted owner views.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CatalogRoundTripPreservesDelegatedAuthorization()
    {
        var catalog = Apply(Apply(SqlSecurityCatalog.Empty, CreateReader), CreateGuest);
        catalog = Apply(catalog, "GRANT SELECT, UPDATE ON TABLE entries TO reader WITH GRANT OPTION", Entries);
        catalog = Apply(catalog, GrantGuest, Entries, Reader);
        catalog = catalog.WithOwnerView("z_report", MainPath).WithOwnerView("a_report", ["tenant", "main"]);
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            catalog.Write(writer);
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        var restored = SqlSecurityCatalog.Read(document.RootElement);
        const int ownerViewsIndex = 4;
        await Assert.That(document.RootElement[ownerViewsIndex][0][0].GetString()).IsEqualTo("a_report");
        await Assert.That(restored.Revision).IsEqualTo(catalog.Revision);
        await Assert.That(restored.Identity(SqlSecurityObjectKind.Table, Entries)).IsEqualTo(catalog.Identity(SqlSecurityObjectKind.Table, Entries));
        await Assert.That(restored.Allows(Guest, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsTrue();
        await Assert.That(restored.Allows(Guest, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Update)).IsFalse();
        await Assert.That(restored.IsOwnerView("z_report")).IsTrue();
    }

    /// <summary>Applies a complete security command to its resolved target.</summary>
    /// <param name="catalog">Current permissions.</param>
    /// <param name="sql">Security SQL.</param>
    /// <param name="name">Resolved target.</param>
    /// <param name="principal">Authenticated grantor.</param>
    /// <returns>Updated permissions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlSecurityCatalog Apply(SqlSecurityCatalog catalog, string sql, string? name = null, string principal = SqlSecurityCatalog.Owner) =>
        catalog.Apply(SqlSecurityStatement.TryParse(sql)!, principal, name);
}
