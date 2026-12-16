// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Deferred column default evaluated once for every missing value.</summary>
/// <param name="Name">Sequence identifier.</param>
internal sealed record SqlNext(string Name)
{
    /// <summary>Evaluates a generated default or preserves an explicit value.</summary>
    /// <param name="value">Input field.</param>
    /// <param name="transaction">Staged sequence state.</param>
    /// <returns>Scalar field value.</returns>
    internal static object? Resolve(object? value, DatabaseTransaction transaction) =>
        value is SqlNext next ? transaction.NextValue(next.Name) : value;
}
