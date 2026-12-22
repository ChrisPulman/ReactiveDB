// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>An exact Avro decimal represented by an unscaled integer and decimal scale.</summary>
/// <param name="UnscaledValue">Signed unscaled integer.</param>
/// <param name="Scale">Number of decimal places.</param>
[System.Diagnostics.DebuggerDisplay("UnscaledValue = {UnscaledValue}, Scale = {Scale}")]
public readonly record struct AvroDecimal(BigInteger UnscaledValue, int Scale);
