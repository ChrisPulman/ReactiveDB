// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Selects the reference or the vectorized implementation of a batch operator.</summary>
internal enum VectorExecution
{
    /// <summary>Reads one logical row at a time through the shared logical interface.</summary>
    Scalar = 0,

    /// <summary>Uses encoding-aware and SIMD kernels.</summary>
    Vector = 1,
}
