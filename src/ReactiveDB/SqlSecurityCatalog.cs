// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Immutable permissions captured and published with a database catalog.</summary>
internal sealed class SqlSecurityCatalog
{
    /// <summary>Fixed identity of the trusted local host.</summary>
    internal const string Owner = "local_owner";

    /// <summary>Database-wide grant target.</summary>
    internal const string DatabaseName = SqlInformation.Catalog;

    /// <summary>Declared role names.</summary>
    private readonly ImmutableArray<string> _roles;

    /// <summary>Role membership edges.</summary>
    private readonly ImmutableArray<Membership> _memberships;

    /// <summary>Object privilege grants.</summary>
    private readonly ImmutableArray<Grant> _grants;

    /// <summary>Initializes a new instance of the <see cref="SqlSecurityCatalog"/> class.</summary>
    /// <param name="roles">Declared roles.</param>
    /// <param name="memberships">Membership edges.</param>
    /// <param name="grants">Privilege grants.</param>
    /// <param name="revision">Catalog revision.</param>
    private SqlSecurityCatalog(ImmutableArray<string> roles, ImmutableArray<Membership> memberships, ImmutableArray<Grant> grants, long revision)
    {
        _roles = roles;
        _memberships = memberships;
        _grants = grants;
        Revision = revision;
    }

    /// <summary>Gets the empty authorization catalog.</summary>
    internal static SqlSecurityCatalog Empty { get; } = new([], [], [], 0);

    /// <summary>Gets the revision of this authorization catalog.</summary>
    internal long Revision { get; }

    /// <summary>Gets whether there is authorization content to persist.</summary>
    internal bool IsEmpty => _roles.IsEmpty;

    /// <summary>Gets the owner-authorized view search paths.</summary>
    private ImmutableDictionary<string, ImmutableArray<string>> OwnerViews { get; init; } =
        ImmutableDictionary.Create<string, ImmutableArray<string>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tests for the trusted identity.</summary>
    /// <param name="principal">Host identity.</param>
    /// <returns>Whether the host selected the local owner.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsOwner(string principal) => Equal(principal, Owner);

    /// <summary>Restores and validates complete permission records.</summary>
    /// <param name="element">Catalog payload element.</param>
    /// <returns>Restored permissions.</returns>
    internal static SqlSecurityCatalog Read(JsonElement element)
    {
        const int width = 5;
        if (element.GetArrayLength() != width || element[0].GetInt64() <= 0)
        {
            throw InvalidCatalog();
        }

        var state = Empty;
        foreach (var role in element[1].EnumerateArray())
        {
            state = state.CreateRole(RecoveryContent.Text(role));
        }

        var memberships = ReadMemberships(element[2], state);
        var restored = ReadGrants(element[3], state);
        if (Supported(memberships, restored).Length != restored.Length)
        {
            throw InvalidCatalog();
        }

        return new(state._roles, memberships, restored, element[0].GetInt64()) { OwnerViews = ReadViews(element[width - 1], state) };
    }

    /// <summary>Creates a sanitized authorization exception.</summary>
    /// <returns>Access failure with no object details.</returns>
    internal static UnauthorizedAccessException Denied() => new("SQL access denied.");

    /// <summary>Checks whether a view executes with owner authorization.</summary>
    /// <param name="name">View catalog key.</param>
    /// <returns>Whether owner authorization applies.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsOwnerView(string name) => OwnerViews.ContainsKey(name);

    /// <summary>Records an owner-authorized view search path.</summary>
    /// <param name="name">View catalog key.</param>
    /// <param name="path">Captured schema path.</param>
    /// <returns>Updated catalog.</returns>
    /// <exception cref="InvalidOperationException">The catalog has no roles.</exception>
    internal SqlSecurityCatalog WithOwnerView(string name, string[] path) =>
        IsEmpty
            ? throw new InvalidOperationException("Create a role before defining an owner-authorized view.")
            : Next(_roles, _memberships, _grants).WithViews(OwnerViews.SetItem(name, [.. path]));

    /// <summary>Removes owner authorization for a view.</summary>
    /// <param name="name">View catalog key.</param>
    /// <returns>Updated catalog.</returns>
    internal SqlSecurityCatalog WithoutOwnerView(string name) =>
        !IsOwnerView(name) ? this : Next(_roles, _memberships, _grants).WithViews(OwnerViews.Remove(name));

    /// <summary>Tests whether a principal holds a privilege through an effective role.</summary>
    /// <param name="principal">Host identity.</param>
    /// <param name="kind">Target kind.</param>
    /// <param name="name">Resolved catalog key.</param>
    /// <param name="privilege">Required privilege.</param>
    /// <returns>Whether the privilege is available.</returns>
    internal bool Allows(string principal, SqlSecurityObjectKind kind, string name, SqlPrivilege privilege) =>
        IsOwner(principal) || (Effective(principal, _memberships) is var roles
            && _grants.Any(grant => grant.Privilege == privilege && grant.Matches(kind, name) && roles.Contains(grant.Grantee)));

    /// <summary>Gets the stable identity of an object with grants.</summary>
    /// <param name="kind">Target kind.</param>
    /// <param name="name">Resolved catalog key.</param>
    /// <returns>Stable identity or an empty identifier.</returns>
    internal Guid Identity(SqlSecurityObjectKind kind, string name)
    {
        foreach (var grant in _grants)
        {
            if (grant.Matches(kind, name))
            {
                return grant.Identity;
            }
        }

        return Guid.Empty;
    }

    /// <summary>Applies one role administration statement.</summary>
    /// <param name="statement">Parsed statement.</param>
    /// <param name="principal">Authenticated grantor.</param>
    /// <param name="name">Resolved catalog key for object grants.</param>
    /// <returns>New authorization catalog.</returns>
    internal SqlSecurityCatalog Apply(SqlSecurityStatement statement, string principal, string? name)
    {
        if (statement.Action is SqlSecurityAction.GrantPrivilege or SqlSecurityAction.RevokePrivilege)
        {
            return ChangeGrants(statement, principal, name!);
        }

        if (!IsOwner(principal))
        {
            throw Denied();
        }

        return statement.Action switch
        {
            SqlSecurityAction.CreateRole => CreateRole(statement.Roles[0]),
            SqlSecurityAction.DropRole => DropRole(statement.Roles[0]),
            _ => ChangeMembership(statement),
        };
    }

    /// <summary>Removes grants when a catalog object is destroyed.</summary>
    /// <param name="kind">Target kind.</param>
    /// <param name="name">Resolved catalog key.</param>
    /// <returns>Updated permissions.</returns>
    internal SqlSecurityCatalog Remove(SqlSecurityObjectKind kind, string name)
    {
        var remaining = _grants.RemoveAll(grant => grant.Matches(kind, name));
        return remaining == _grants ? this : Next(_roles, _memberships, remaining);
    }

    /// <summary>Renames grants with their object.</summary>
    /// <param name="kind">Target kind.</param>
    /// <param name="name">Old catalog key.</param>
    /// <param name="destination">New catalog key.</param>
    /// <returns>Updated permissions.</returns>
    internal SqlSecurityCatalog Rename(SqlSecurityObjectKind kind, string name, string destination) =>
        Identity(kind, name) == Guid.Empty ? this : Next(
            _roles,
            _memberships,
            [.. _grants.Select(grant => grant.Matches(kind, name) ? grant with { Name = destination } : grant)]);

    /// <summary>Writes permission records without reflection-based serialization.</summary>
    /// <param name="writer">Catalog payload writer.</param>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(Revision);
        writer.WriteStartArray();
        foreach (var role in _roles)
        {
            writer.WriteStringValue(role);
        }

        writer.WriteEndArray();
        writer.WriteStartArray();
        foreach (var membership in _memberships)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(membership.Role);
            writer.WriteStringValue(membership.Grantee);
            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteStartArray();
        foreach (var grant in _grants)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(grant.Grantor);
            writer.WriteStringValue(grant.Grantee);
            writer.WriteNumberValue((int)grant.Kind);
            writer.WriteStringValue(grant.Name);
            writer.WriteStringValue(grant.Identity);
            writer.WriteNumberValue((int)grant.Privilege);
            writer.WriteBooleanValue(grant.Option);
            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteStartArray();
        var names = new List<string>(OwnerViews.Keys);
        names.Sort(StringComparer.Ordinal);
        foreach (var name in names)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(name);
            foreach (var schema in OwnerViews[name])
            {
                writer.WriteStringValue(schema);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteEndArray();
    }

    /// <summary>Restores membership edges.</summary>
    /// <param name="element">Membership records.</param>
    /// <param name="state">Declared roles.</param>
    /// <returns>Validated edges.</returns>
    private static ImmutableArray<Membership> ReadMemberships(JsonElement element, SqlSecurityCatalog state)
    {
        const int edgeWidth = 2;
        var memberships = state._memberships;
        foreach (var edge in element.EnumerateArray())
        {
            if (edge.GetArrayLength() != edgeWidth)
            {
                throw InvalidCatalog();
            }

            var role = RecoveryContent.Text(edge[0]);
            var grantee = RecoveryContent.Text(edge[1]);
            state.RequireRole(role);
            state.RequireRole(grantee);
            memberships = AddMembership(memberships, role, grantee);
        }

        return memberships;
    }

    /// <summary>Restores grants with a one-to-one object identity mapping.</summary>
    /// <param name="element">Grant records.</param>
    /// <param name="state">Declared roles.</param>
    /// <returns>Validated grants.</returns>
    private static ImmutableArray<Grant> ReadGrants(JsonElement element, SqlSecurityCatalog state)
    {
        var grants = ImmutableArray.CreateBuilder<Grant>();
        var identities = new Dictionary<Guid, Grant>();
        foreach (var row in element.EnumerateArray())
        {
            var grant = ReadGrant(row, state);
            foreach (var previous in grants)
            {
                if (previous.Matches(grant.Kind, grant.Name) && previous.Identity != grant.Identity)
                {
                    throw InvalidCatalog();
                }
            }

            if (identities.TryGetValue(grant.Identity, out var owner) && !owner.Matches(grant.Kind, grant.Name))
            {
                throw InvalidCatalog();
            }

            identities[grant.Identity] = grant;
            grants.Add(grant);
        }

        return grants.ToImmutable();
    }

    /// <summary>Restores owner-authorized view search paths.</summary>
    /// <param name="element">View records.</param>
    /// <param name="state">Declared roles.</param>
    /// <returns>Validated paths.</returns>
    private static ImmutableDictionary<string, ImmutableArray<string>> ReadViews(JsonElement element, SqlSecurityCatalog state)
    {
        const int minimumWidth = 2;
        var views = state.OwnerViews.ToBuilder();
        foreach (var row in element.EnumerateArray())
        {
            if (row.GetArrayLength() < minimumWidth || state.IsEmpty)
            {
                throw InvalidCatalog();
            }

            var cells = row.EnumerateArray();
            _ = cells.MoveNext();
            var name = RecoveryContent.Text(cells.Current);
            var path = ImmutableArray.CreateBuilder<string>();
            while (cells.MoveNext())
            {
                path.Add(RecoveryContent.Text(cells.Current));
            }

            views.Add(name, path.ToImmutable());
        }

        return views.ToImmutable();
    }

    /// <summary>Restores a privilege grant.</summary>
    /// <param name="row">Row.</param>
    /// <param name="state">State.</param>
    /// <returns>Result of the catalog operation.</returns>
    private static Grant ReadGrant(JsonElement row, SqlSecurityCatalog state)
    {
        const int recordWidth = 7;
        if (row.GetArrayLength() != recordWidth)
        {
            throw InvalidCatalog();
        }

        var cells = row.EnumerateArray();
        _ = cells.MoveNext();
        var grantor = RecoveryContent.Text(cells.Current);
        _ = cells.MoveNext();
        var grantee = RecoveryContent.Text(cells.Current);
        _ = cells.MoveNext();
        var kind = (SqlSecurityObjectKind)cells.Current.GetInt32();
        _ = cells.MoveNext();
        var name = RecoveryContent.Text(cells.Current);
        _ = cells.MoveNext();
        var identity = cells.Current.GetGuid();
        _ = cells.MoveNext();
        var privilege = (SqlPrivilege)cells.Current.GetInt32();
        _ = cells.MoveNext();
        var option = cells.Current.GetBoolean();
        state.RequireRole(grantee);
        if (!IsOwner(grantor))
        {
            state.RequireRole(grantor);
        }

        if (!Enum.IsDefined(kind) || !Enum.IsDefined(privilege) || identity == Guid.Empty || name.Length == 0)
        {
            throw InvalidCatalog();
        }

        return new(grantor, grantee, kind, name, identity, privilege, option);
    }

    /// <summary>Creates a malformed catalog error.</summary>
    /// <returns>Result of the catalog operation.</returns>
    private static InvalidDataException InvalidCatalog() => new("Invalid SQL authorization catalog.");

    /// <summary>Compares catalog names.</summary>
    /// <param name="left">Left.</param>
    /// <param name="right">Right.</param>
    /// <returns>Result of the catalog operation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Equal(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    /// <summary>Expands inherited role memberships.</summary>
    /// <param name="principal">Principal.</param>
    /// <param name="memberships">Memberships.</param>
    /// <returns>Result of the catalog operation.</returns>
    private static HashSet<string> Effective(string principal, ImmutableArray<Membership> memberships)
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { principal };
        var stack = new Stack<string>();
        stack.Push(principal);
        while (stack.TryPop(out var grantee))
        {
            foreach (var edge in memberships)
            {
                if (Equal(edge.Grantee, grantee) && roles.Add(edge.Role))
                {
                    stack.Push(edge.Role);
                }
            }
        }

        return roles;
    }

    /// <summary>Adds a cycle-free membership edge.</summary>
    /// <param name="memberships">Memberships.</param>
    /// <param name="role">Role.</param>
    /// <param name="grantee">Grantee.</param>
    /// <returns>Result of the catalog operation.</returns>
    /// <exception cref="InvalidOperationException">The membership would introduce a cycle.</exception>
    private static ImmutableArray<Membership> AddMembership(ImmutableArray<Membership> memberships, string role, string grantee)
    {
        if (Effective(role, memberships).Contains(grantee))
        {
            throw new InvalidOperationException("Role membership would introduce a cycle.");
        }

        return memberships.Any(edge => Equal(edge.Role, role) && Equal(edge.Grantee, grantee))
            ? memberships
            : memberships.Add(new(role, grantee));
    }

    /// <summary>Checks an effective grant option.</summary>
    /// <param name="grants">Grants.</param>
    /// <param name="roles">Roles.</param>
    /// <param name="identity">Identity.</param>
    /// <param name="privilege">Privilege.</param>
    /// <returns>Result of the catalog operation.</returns>
    private static bool CanDelegate(IEnumerable<Grant> grants, HashSet<string> roles, Guid identity, SqlPrivilege privilege)
    {
        foreach (var grant in grants)
        {
            if (grant.Option && grant.Identity == identity && grant.Privilege == privilege && roles.Contains(grant.Grantee))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds grants backed by owner authorization.</summary>
    /// <param name="memberships">Memberships.</param>
    /// <param name="grants">Grants.</param>
    /// <returns>Result of the catalog operation.</returns>
    private static ImmutableArray<Grant> Supported(ImmutableArray<Membership> memberships, ImmutableArray<Grant> grants)
    {
        var supported = new HashSet<Grant>();
        var size = -1;
        while (size != supported.Count)
        {
            size = supported.Count;
            foreach (var grant in grants)
            {
                if (IsOwner(grant.Grantor) || CanDelegate(supported, Effective(grant.Grantor, memberships), grant.Identity, grant.Privilege))
                {
                    _ = supported.Add(grant);
                }
            }
        }

        return grants.RemoveAll(grant => !supported.Contains(grant));
    }

    /// <summary>Updates one grant record.</summary>
    /// <param name="grants">Grants.</param>
    /// <param name="requested">Requested.</param>
    /// <param name="statement">Statement.</param>
    /// <returns>Result of the catalog operation.</returns>
    private static ImmutableArray<Grant> ChangeGrant(ImmutableArray<Grant> grants, Grant requested, SqlSecurityStatement statement)
    {
        for (var index = 0; index < grants.Length; index++)
        {
            var old = grants[index];
            if (old.Identity != requested.Identity || old.Privilege != requested.Privilege
                || !Equal(old.Grantor, requested.Grantor) || !Equal(old.Grantee, requested.Grantee))
            {
                continue;
            }

            if (statement.Action == SqlSecurityAction.GrantPrivilege)
            {
                return grants.SetItem(index, old with { Option = old.Option || requested.Option });
            }

            return statement.GrantOptionOnly ? grants.SetItem(index, old with { Option = false }) : grants.RemoveAt(index);
        }

        return statement.Action == SqlSecurityAction.GrantPrivilege ? grants.Add(requested) : grants;
    }

    /// <summary>Removes a privilege, or only its delegation, whoever granted it.</summary>
    /// <param name="grants">Grants.</param>
    /// <param name="requested">Target of the revocation.</param>
    /// <param name="optionOnly">Whether only the delegation is removed.</param>
    /// <returns>Result of the catalog operation.</returns>
    private static ImmutableArray<Grant> RevokeEveryGrantor(ImmutableArray<Grant> grants, Grant requested, bool optionOnly)
    {
        var remaining = ImmutableArray.CreateBuilder<Grant>(grants.Length);
        foreach (var grant in grants)
        {
            var matches = grant.Identity == requested.Identity && grant.Privilege == requested.Privilege && Equal(grant.Grantee, requested.Grantee);
            if (!matches)
            {
                remaining.Add(grant);
            }
            else if (optionOnly)
            {
                remaining.Add(grant with { Option = false });
            }
        }

        return remaining.ToImmutable();
    }

    /// <summary>Replaces the owner-authorized view paths.</summary>
    /// <param name="views">View search paths.</param>
    /// <returns>Updated catalog.</returns>
    private SqlSecurityCatalog WithViews(ImmutableDictionary<string, ImmutableArray<string>> views) =>
        new(_roles, _memberships, _grants, Revision) { OwnerViews = views };

    /// <summary>Creates the next catalog revision.</summary>
    /// <param name="roles">Roles.</param>
    /// <param name="memberships">Memberships.</param>
    /// <param name="grants">Grants.</param>
    /// <returns>Result of the catalog operation.</returns>
    private SqlSecurityCatalog Next(ImmutableArray<string> roles, ImmutableArray<Membership> memberships, ImmutableArray<Grant> grants) =>
        new(roles, memberships, grants, checked(Revision + 1)) { OwnerViews = OwnerViews };

    /// <summary>Adds a role.</summary>
    /// <param name="role">Role.</param>
    /// <returns>Result of the catalog operation.</returns>
    /// <exception cref="InvalidOperationException">The role already exists.</exception>
    private SqlSecurityCatalog CreateRole(string role)
    {
        if (IsOwner(role) || _roles.Any(existing => Equal(existing, role)))
        {
            throw new InvalidOperationException("Role already exists.");
        }

        return Next(_roles.Add(role), _memberships, _grants);
    }

    /// <summary>Removes an unused role.</summary>
    /// <param name="role">Role.</param>
    /// <returns>Result of the catalog operation.</returns>
    /// <exception cref="InvalidOperationException">The role still has dependencies.</exception>
    private SqlSecurityCatalog DropRole(string role)
    {
        RequireRole(role);
        if ((_roles.Length == 1 && !OwnerViews.IsEmpty) || _memberships.Any(edge => Equal(edge.Role, role) || Equal(edge.Grantee, role))
            || _grants.Any(grant => Equal(grant.Grantor, role) || Equal(grant.Grantee, role)))
        {
            throw new InvalidOperationException("Role has dependencies.");
        }

        return Next(_roles.RemoveAll(existing => Equal(existing, role)), _memberships, _grants);
    }

    /// <summary>Requires a declared role.</summary>
    /// <param name="role">Role.</param>
    private void RequireRole(string role)
    {
        if (!_roles.Any(existing => Equal(existing, role)))
        {
            throw Denied();
        }
    }

    /// <summary>Applies membership changes.</summary>
    /// <param name="statement">Statement.</param>
    /// <returns>Result of the catalog operation.</returns>
    private SqlSecurityCatalog ChangeMembership(SqlSecurityStatement statement)
    {
        var memberships = _memberships;
        foreach (var role in statement.Roles)
        {
            RequireRole(role);
            foreach (var grantee in statement.Grantees)
            {
                RequireRole(grantee);
                memberships = statement.Action == SqlSecurityAction.GrantMembership
                    ? AddMembership(memberships, role, grantee)
                    : memberships.RemoveAll(edge => Equal(edge.Role, role) && Equal(edge.Grantee, grantee));
            }
        }

        return AfterRevocation(statement, memberships, _grants);
    }

    /// <summary>Applies privilege changes.</summary>
    /// <param name="statement">Statement.</param>
    /// <param name="principal">Principal.</param>
    /// <param name="name">Name.</param>
    /// <returns>Result of the catalog operation.</returns>
    private SqlSecurityCatalog ChangeGrants(SqlSecurityStatement statement, string principal, string name)
    {
        var kind = statement.ObjectKind!.Value;
        var identity = Identity(kind, name);
        identity = identity == Guid.Empty ? Guid.NewGuid() : identity;
        var effective = Effective(principal, _memberships);
        var grants = _grants;
        foreach (var privilege in statement.Privileges)
        {
            if (!IsOwner(principal) && !CanDelegate(_grants, effective, identity, privilege))
            {
                throw Denied();
            }

            foreach (var grantee in statement.Grantees)
            {
                RequireRole(grantee);
                var requested = new Grant(principal, grantee, kind, name, identity, privilege, statement.GrantOption);
                grants = statement.Action == SqlSecurityAction.RevokePrivilege && IsOwner(principal)
                    ? RevokeEveryGrantor(grants, requested, statement.GrantOptionOnly)
                    : ChangeGrant(grants, requested, statement);
            }
        }

        return AfterRevocation(statement, _memberships, grants);
    }

    /// <summary>Validates dependent grants.</summary>
    /// <param name="statement">Statement.</param>
    /// <param name="memberships">Memberships.</param>
    /// <param name="grants">Grants.</param>
    /// <returns>Result of the catalog operation.</returns>
    /// <exception cref="InvalidOperationException">Dependent grants require an explicit cascade.</exception>
    private SqlSecurityCatalog AfterRevocation(SqlSecurityStatement statement, ImmutableArray<Membership> memberships, ImmutableArray<Grant> grants)
    {
        var supported = Supported(memberships, grants);
        if (supported.Length != grants.Length && !statement.Cascade)
        {
            throw new InvalidOperationException("Dependent grants require CASCADE.");
        }

        return Next(_roles, memberships, supported);
    }

    /// <summary>One role membership edge.</summary>
    /// <param name="Role">Inherited role.</param>
    /// <param name="Grantee">Receiving role.</param>
    private sealed record Membership(string Role, string Grantee);

    /// <summary>One object privilege grant.</summary>
    /// <param name="Grantor">Grantor.</param>
    /// <param name="Grantee">Grantee.</param>
    /// <param name="Kind">Kind.</param>
    /// <param name="Name">Name.</param>
    /// <param name="Identity">Identity.</param>
    /// <param name="Privilege">Privilege.</param>
    /// <param name="Option">Option.</param>
    private sealed record Grant(string Grantor, string Grantee, SqlSecurityObjectKind Kind, string Name, Guid Identity, SqlPrivilege Privilege, bool Option)
    {
        /// <summary>Checks the grant target.</summary>
        /// <param name="kind">Target kind.</param>
        /// <param name="name">Target name.</param>
        /// <returns>Whether the target matches.</returns>
        internal bool Matches(SqlSecurityObjectKind kind, string name) =>
            Kind == kind && Name.Equals(name, kind == SqlSecurityObjectKind.Destination ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }
}
