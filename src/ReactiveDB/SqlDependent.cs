// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares dependent accessors and the bound predicate with the asynchronous outer scan.</summary>
/// <typeparam name="T">Outer row with its captured operands.</typeparam>
internal sealed class SqlDependent<T>
{
    /// <summary>Gets the accessors for completed operands.</summary>
    internal Dictionary<string, Func<T, object?>> Bindings { get; } = [];

    /// <summary>Gets or sets the predicate to evaluate before computing the projection.</summary>
    internal Func<T, bool?>? Filter { get; set; }
}
