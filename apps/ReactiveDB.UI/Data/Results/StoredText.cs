// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>Stands for a stored value whose type cannot be rebuilt, keeping what the interface shows.</summary>
/// <param name="Type">Name of the original type.</param>
/// <param name="Text">Complete text of the value.</param>
/// <param name="IsNumeric">Whether the value reads as a number.</param>
internal sealed record StoredText(string Type, string Text, bool IsNumeric)
{
    /// <inheritdoc/>
    public override string ToString() => Text;
}
