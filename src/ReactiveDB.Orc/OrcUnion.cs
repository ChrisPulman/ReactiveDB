// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One tagged value from an ORC union column.</summary>
/// <param name="Tag">Zero-based index of the selected child type.</param>
/// <param name="Value">Decoded child value, which may be null.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public readonly record struct OrcUnion(byte Tag, object? Value);
