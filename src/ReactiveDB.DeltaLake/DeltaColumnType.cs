// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Nested fields below a mapped column. Types without named fields have no instance.</summary>
/// <param name="Fields">Struct fields, or null for a list or map.</param>
/// <param name="IsMap">Whether the value is a map.</param>
/// <param name="Key">Mapped key type of a map.</param>
/// <param name="Value">Mapped value type of a map, or element type of a list.</param>
internal sealed record DeltaColumnType(DeltaColumn[]? Fields, bool IsMap, DeltaColumnType? Key, DeltaColumnType? Value);
