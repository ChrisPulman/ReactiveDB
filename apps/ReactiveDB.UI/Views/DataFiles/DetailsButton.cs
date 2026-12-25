// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.DataFiles;

/// <summary>Button of the Details section.</summary>
/// <param name="Command">Identity of the command that it runs. Without this command there is no button.</param>
/// <param name="List">Title of the only list that shows the button, or null for all.</param>
internal sealed record DetailsButton(string Command, string? List = null);
