// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Comparison of a column against a constant under SQL ordering.</summary>
internal enum VectorComparison
{
    /// <summary>Column equals the constant.</summary>
    Equal = 0,

    /// <summary>Column differs from the constant.</summary>
    NotEqual = 1,

    /// <summary>Column sorts before the constant.</summary>
    Less = 2,

    /// <summary>Column sorts before or equals the constant.</summary>
    LessOrEqual = 3,

    /// <summary>Column sorts after the constant.</summary>
    Greater = 4,

    /// <summary>Column sorts after or equals the constant.</summary>
    GreaterOrEqual = 5,
}
