// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>What an action of an administration list works on.</summary>
/// <param name="Context">Page and source.</param>
/// <param name="Selected">Selected row, or null.</param>
/// <param name="Refresh">Reads the list again.</param>
internal sealed record AdminTarget(SectionContext Context, AdminRow? Selected, Action Refresh)
{
    /// <summary>Gets the application.</summary>
    internal AppShell Shell => Context.Shell;

    /// <summary>Gets the row of an action that needs one.</summary>
    internal AdminRow Row => Selected ?? throw new InvalidOperationException("Select a row first.");
}
