// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Diagnostics;

namespace ReactiveDB;

/// <summary>ORC physical type metadata.</summary>
/// <param name="Kind">ORC type kind identifier.</param>
/// <param name="Children">Child type identifiers.</param>
/// <param name="FieldNames">Struct field names.</param>
[DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcType(int Kind, IReadOnlyList<ulong> Children, IReadOnlyList<string> FieldNames)
{
    /// <summary>Gets the declared maximum length for bounded character types, when present.</summary>
    public uint? MaximumLength { get; init; }

    /// <summary>Gets the declared decimal precision, when present.</summary>
    public uint? Precision { get; init; }

    /// <summary>Gets the declared decimal scale, when present.</summary>
    public uint? Scale { get; init; }

    /// <summary>Gets the type's key and value attributes.</summary>
    public IReadOnlyDictionary<string, string> Attributes { get; init; } = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>Gets the file calendar carried through physical date projections.</summary>
    internal OrcCalendar Calendar { get; init; }
}
