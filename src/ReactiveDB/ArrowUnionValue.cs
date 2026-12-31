// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>A selected Arrow union alternative, including its nullable child value.</summary>
/// <param name="TypeId">The schema's nonnegative signed-byte type code.</param>
/// <param name="Value">The selected child payload; null represents a null child.</param>
[DebuggerDisplay("TypeId = {TypeId}, Value = {Value}")]
public readonly record struct ArrowUnionValue(int TypeId, object? Value);
