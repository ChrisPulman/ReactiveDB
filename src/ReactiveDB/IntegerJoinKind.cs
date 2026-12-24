// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies which rows an integer equijoin emits.</summary>
public enum IntegerJoinKind
{
    /// <summary>Emits matching pairs of rows.</summary>
    Inner = 0,

    /// <summary>Emits matching pairs and unmatched left rows.</summary>
    Left = 1,

    /// <summary>Emits matching pairs and unmatched right rows.</summary>
    Right = 2,

    /// <summary>Emits matching pairs and unmatched rows from both sides.</summary>
    Full = 3,

    /// <summary>Emits each left row with a match once, without a right row.</summary>
    Semi = 4,

    /// <summary>Emits each left row without a match once, without a right row.</summary>
    Anti = 5,
}
