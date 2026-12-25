// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Stored;

namespace ReactiveDB.UI.State;

/// <summary>The text of an editor, kept until its source is opened again.</summary>
/// <param name="Location">Location of the source.</param>
/// <param name="Title">Editor title.</param>
/// <param name="Sql">Complete text.</param>
/// <param name="File">SQL file that the editor shows, or null.</param>
/// <param name="Query">Named query that the editor shows, or null.</param>
internal sealed record SavedEditor(string Location, string Title, string Sql, SqlFile? File = null, SavedQuery? Query = null);
