// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Catalog permission mutations.</summary>
internal enum SqlSecurityAction
{
    /// <summary>Create a role.</summary>
    CreateRole = 0,

    /// <summary>Drop a role.</summary>
    DropRole = 1,

    /// <summary>Grant role membership.</summary>
    GrantMembership = 2,

    /// <summary>Revoke role membership.</summary>
    RevokeMembership = 3,

    /// <summary>Grant object privileges.</summary>
    GrantPrivilege = 4,

    /// <summary>Revoke object privileges.</summary>
    RevokePrivilege = 5,
}
