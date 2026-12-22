// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes callback result stability as metadata; execution does not cache results based on this value.</summary>
public enum ScalarVolatility
{
    /// <summary>Equal inputs have equal results.</summary>
    Immutable = 0,

    /// <summary>Results remain stable within a statement.</summary>
    Stable = 1,

    /// <summary>Every call may have an observable effect.</summary>
    Volatile = 2,
}
