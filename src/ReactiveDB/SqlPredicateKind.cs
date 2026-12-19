// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Classifies a failure-free conjunct recognized by access-path selection.</summary>
internal enum SqlPredicateKind
{
    /// <summary>Column equals a type-compatible constant.</summary>
    Equality = 0,

    /// <summary>Column belongs to a constant list.</summary>
    List = 1,

    /// <summary>Column is NULL.</summary>
    IsNull = 2,

    /// <summary>Column is not NULL.</summary>
    IsNotNull = 3,

    /// <summary>Column is ordered against or differs from a type-compatible constant.</summary>
    Comparison = 4,
}
