// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>What an undo does with rows that were changed again after the change to undo.</summary>
internal enum UndoConflictPolicy
{
    /// <summary>Changes nothing and reports the rows.</summary>
    Report = 0,

    /// <summary>Returns them to their earlier values too.</summary>
    Overwrite = 1,

    /// <summary>Leaves them as they are and restores the others.</summary>
    Skip = 2,
}
