// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Identifies a prepared line by its unchanged text object, so that long lines are never compared.</summary>
/// <param name="Text">Text of the line.</param>
/// <param name="State">State at the start of the line.</param>
internal readonly record struct CodeLineKey(string Text, int State)
{
    /// <summary>Compares two lines.</summary>
    /// <param name="other">Other line.</param>
    /// <returns>Whether they are the same object in the same state.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(CodeLineKey other) => ReferenceEquals(Text, other.Text) && State == other.State;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(Text), State);
}
