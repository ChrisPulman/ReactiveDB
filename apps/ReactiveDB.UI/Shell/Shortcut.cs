// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Keys that a control handles itself, listed together with the shortcuts of commands.</summary>
/// <param name="Group">Section of the list.</param>
/// <param name="Keys">Keys as text.</param>
/// <param name="Text">Effect.</param>
internal sealed record Shortcut(CommandGroup Group, string Keys, string Text);
