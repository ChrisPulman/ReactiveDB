// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Extent of the rights that a form gives.</summary>
internal enum GrantLevel
{
    /// <summary>Reading rows.</summary>
    Read = 0,

    /// <summary>Reading, adding, changing and deleting rows.</summary>
    Change = 1,

    /// <summary>Everything, including changes to the structure.</summary>
    All = 2,
}
