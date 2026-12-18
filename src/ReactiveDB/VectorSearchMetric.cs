// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exact search ranking metrics.</summary>
internal enum VectorSearchMetric
{
    /// <summary>Straight-line distance.</summary>
    Euclidean = 0,
    /// <summary>One minus cosine similarity.</summary>
    Cosine = 1,
    /// <summary>Negative dot product.</summary>
    InnerProduct = 2,
}
