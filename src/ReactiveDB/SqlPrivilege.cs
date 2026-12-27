// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Supported independently authorized operations.</summary>
internal enum SqlPrivilege
{
    /// <summary>Connect to a database.</summary>
    Connect = 0,

    /// <summary>Resolve objects in a schema.</summary>
    Usage = 1,

    /// <summary>Read rows.</summary>
    Select = 2,

    /// <summary>Insert rows.</summary>
    Insert = 3,

    /// <summary>Update rows.</summary>
    Update = 4,

    /// <summary>Delete rows.</summary>
    Delete = 5,

    /// <summary>Invoke a function or macro.</summary>
    Execute = 6,

    /// <summary>Access a destination.</summary>
    Use = 7,
}
