// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Tables;

/// <summary>One value of a row that was changed at two places.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Original">Text of the value before both changes.</param>
/// <param name="Mine">Text of the value that is not stored.</param>
/// <param name="Current">Text of the stored value.</param>
internal sealed record ConflictField(string Name, string Original, string Mine, string Current)
{
    /// <summary>Gets a value indicating whether the choice between the versions decides the value.</summary>
    internal bool IsDisputed { get; init; }
}
