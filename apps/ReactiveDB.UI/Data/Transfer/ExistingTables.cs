// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>What a copy does with tables that the destination already has.</summary>
internal enum ExistingTables
{
    /// <summary>Nothing is copied.</summary>
    Stop = 0,

    /// <summary>The existing table is kept and not changed.</summary>
    Skip = 1,

    /// <summary>The rows are added.</summary>
    Add = 2,

    /// <summary>The existing rows are removed first.</summary>
    Replace = 3,
}
