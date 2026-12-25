// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A database that can be queried together with the one of a session.</summary>
/// <param name="Alias">Name used in SQL.</param>
/// <param name="Store">Open database.</param>
/// <param name="IsReadOnly">Whether this session cannot change it.</param>
/// <param name="IsOwned">Whether the session opened it and closes it again.</param>
internal sealed record NativeAttachment(string Alias, NativeStore Store, bool IsReadOnly, bool IsOwned)
{
    /// <summary>Gets the path, or a description of a database in memory.</summary>
    internal string Location => Store.Path ?? "In memory";
}
