// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A nearest vector and its ranking distance.</summary>
/// <typeparam name="TKey">Key type.</typeparam>
/// <param name="Key">Vector key.</param>
/// <param name="Distance">Ascending ranking distance.</param>
internal readonly record struct VectorSearchHit<TKey>(TKey Key, double Distance);
