// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>ORC physical type metadata.</summary>
/// <param name="Kind">ORC type kind identifier.</param>
/// <param name="Children">Child type identifiers.</param>
/// <param name="FieldNames">Struct field names.</param>
[DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcType(int Kind, IReadOnlyList<ulong> Children, IReadOnlyList<string> FieldNames);
