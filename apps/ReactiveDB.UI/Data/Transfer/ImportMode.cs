// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>What an import does with the destination.</summary>
internal enum ImportMode
{
    /// <summary>A new table is created.</summary>
    Create = 0,

    /// <summary>Every row is added.</summary>
    Add = 1,

    /// <summary>Rows with a known key replace the values of the existing row, and the others are added.</summary>
    Update = 2,

    /// <summary>Rows with a known key are left out.</summary>
    AddNew = 3,

    /// <summary>All existing rows are removed first.</summary>
    Replace = 4,
}
