// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Pairs source and target key extraction with their common SQL equality.</summary>
/// <typeparam name="T">Destination row.</typeparam>
/// <param name="Source">Extracts a storable source key.</param>
/// <param name="Probe">Returns a temporary lookup key consumed immediately by the caller.</param>
/// <param name="Comparer">SQL equality and hashing.</param>
internal sealed record SqlMutationPlan<T>(Func<Row, object?> Source, Func<T, object?> Probe, IEqualityComparer<object> Comparer);
