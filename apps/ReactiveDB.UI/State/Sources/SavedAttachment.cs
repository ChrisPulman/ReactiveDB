// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Sources;

/// <summary>A database file that was attached to another one.</summary>
/// <param name="Alias">Name used in SQL.</param>
/// <param name="Path">Full path.</param>
/// <param name="IsReadOnly">Whether changes are refused.</param>
internal sealed record SavedAttachment(string Alias, string Path, bool IsReadOnly);
