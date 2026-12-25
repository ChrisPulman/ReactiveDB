// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>What happens to the destination table when rows are stored.</summary>
internal enum StoreMode
{
    /// <summary>A new table is created. Storing fails when it exists.</summary>
    Create = 0,

    /// <summary>Rows are added to an existing table.</summary>
    Append = 1,

    /// <summary>Existing rows are removed first, in the same transaction.</summary>
    Replace = 2,
}
