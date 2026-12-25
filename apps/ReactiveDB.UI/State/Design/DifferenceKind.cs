// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Design;

/// <summary>Tells how a table or view differs from its counterpart.</summary>
internal enum DifferenceKind
{
    /// <summary>Both are the same.</summary>
    Same = 0,

    /// <summary>It has to be created.</summary>
    Missing = 1,

    /// <summary>It has other columns or other parts.</summary>
    Changed = 2,

    /// <summary>It exists only in the structure that is changed.</summary>
    Extra = 3,
}
