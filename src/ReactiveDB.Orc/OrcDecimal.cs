// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Stores an exact ORC decimal without precision loss.</summary>
/// <param name="UnscaledValue">The signed integer significand.</param>
/// <param name="Scale">The decimal scale; the value is the significand times ten to the negative scale.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public readonly record struct OrcDecimal(BigInteger UnscaledValue, int Scale);
