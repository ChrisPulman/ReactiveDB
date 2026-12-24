// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies a set operation over integer values.</summary>
/// <remarks>
/// Null values compare equal to one another. Distinct operations retain the first
/// qualifying occurrence of each value. Results preserve input order: unions
/// process the left input before the right input, and intersections and differences
/// follow the left input. The All variants preserve duplicates according to their
/// multiplicities; intersections and differences consume the earliest matching
/// left occurrences against the right input.
/// </remarks>
public enum IntegerSetOperation
{
    /// <summary>Returns each distinct value from the left input followed by new values from the right input.</summary>
    Union = 0,

    /// <summary>Returns all values from the left input followed by all values from the right input.</summary>
    UnionAll = 1,

    /// <summary>Returns the first left occurrence of each value present in both inputs.</summary>
    Intersect = 2,

    /// <summary>Returns matching left occurrences up to the number present in the right input.</summary>
    IntersectAll = 3,

    /// <summary>Returns the first left occurrence of each value absent from the right input.</summary>
    Except = 4,

    /// <summary>Returns left occurrences remaining after right occurrences consume their earliest matches.</summary>
    ExceptAll = 5,
}
