// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Text of a page tab.</summary>
/// <param name="Text">Page name, such as a table name.</param>
/// <param name="Source">Name of its data source, or an empty string.</param>
/// <param name="IsChanged">Whether the page holds work that is not saved.</param>
internal sealed record PageTitle(string Text, string Source, bool IsChanged = false);
