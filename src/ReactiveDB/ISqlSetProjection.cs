// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>A scalar scan capable of promoting freshly projected cells before publication.</summary>
internal interface ISqlSetProjection : IAsyncEnumerable<Row>
{
    /// <summary>Applies bound numeric conversions to one independent enumeration.</summary>
    /// <param name="conversions">Optional converter per output ordinal.</param>
    /// <returns>Converted result stream.</returns>
    IAsyncEnumerable<Row> Promote(Func<object, object?>?[] conversions);
}
