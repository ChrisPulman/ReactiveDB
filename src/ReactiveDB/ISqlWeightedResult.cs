// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exposes a completed weighted average from an aggregate state.</summary>
internal interface ISqlWeightedResult
{
    /// <summary>Gets the final weighted result.</summary>
    double Result { get; }
}
