// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>A column of an administration list.</summary>
/// <param name="Title">Name shown to the user, which also finds the value in a row.</param>
/// <param name="Format">How values are shown.</param>
internal sealed record AdminColumn(string Title, AdminFormat Format = AdminFormat.Text);
