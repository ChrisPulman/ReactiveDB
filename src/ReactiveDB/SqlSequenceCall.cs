// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Deferred sequence operation evaluated when constructing a stored row.</summary>
/// <param name="Name">Sequence identifier.</param>
/// <param name="Current">Whether to read the last value without advancing.</param>
internal sealed record SqlSequenceCall(string Name, bool Current = false)
{
    /// <summary>Evaluates a generated default or preserves an explicit value.</summary>
    /// <param name="value">Input field.</param>
    /// <param name="transaction">Staged sequence state.</param>
    /// <returns>Scalar field value.</returns>
    internal static object? Resolve(object? value, DatabaseTransaction transaction) =>
        value switch
        {
            SqlSequenceCall { Current: true } read => transaction.CurrentValue(read.Name),
            SqlSequenceCall next => transaction.NextValue(next.Name),
            _ => value,
        };
}
