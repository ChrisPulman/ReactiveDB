// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Supported security object categories.</summary>
internal enum SqlSecurityObjectKind
{
    /// <summary>Database connection.</summary>
    Database = 0,

    /// <summary>Schema namespace.</summary>
    Schema = 1,

    /// <summary>Stored table.</summary>
    Table = 2,

    /// <summary>Stored view.</summary>
    View = 3,

    /// <summary>Stored function.</summary>
    Function = 4,

    /// <summary>Stored macro.</summary>
    Macro = 5,

    /// <summary>External destination.</summary>
    Destination = 6,
}
