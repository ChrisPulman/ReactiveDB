// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>A detached action from a Delta Lake transaction log.</summary>
/// <remarks>Paths in log metadata are untrusted and require caller validation before any resolution or I/O.</remarks>
[System.Diagnostics.DebuggerDisplay("{Name,nq} version {Version} ordinal {Ordinal}")]
public sealed class DeltaLakeAction
{
    /// <summary>Initializes a new instance of the <see cref="DeltaLakeAction"/> class.</summary>
    /// <param name="version">Transaction log version.</param>
    /// <param name="ordinal">Zero-based action position in the version.</param>
    /// <param name="name">Action name.</param>
    /// <param name="value">Detached JSON action value.</param>
    internal DeltaLakeAction(long version, long ordinal, string name, JsonElement value)
    {
        Version = version;
        Ordinal = ordinal;
        Name = name;
        Value = value;
    }

    /// <summary>Gets the transaction log version.</summary>
    public long Version { get; }

    /// <summary>Gets the zero-based action position within the version.</summary>
    public long Ordinal { get; }

    /// <summary>Gets the action name.</summary>
    public string Name { get; }

    /// <summary>Gets the detached JSON action value.</summary>
    public JsonElement Value { get; }

    /// <summary>Gets the file path for an add, remove or cdc action, or null when absent or nontextual.</summary>
    /// <remarks>The path is untrusted metadata and must be validated by the caller before resolution or I/O.</remarks>
    public string? Path => FileProperty("path") is { ValueKind: JsonValueKind.String } path ? path.GetString() : null;

    /// <summary>Gets the data-change flag for an add, remove or cdc action, or null when absent or non-Boolean.</summary>
    public bool? DataChange => FileProperty("dataChange").ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>Finds a property only in a recognized file action object.</summary>
    /// <param name="name">Case-sensitive property name.</param>
    /// <returns>The property value, or an undefined JSON element.</returns>
    private JsonElement FileProperty(string name) =>
        Name is "add" or "remove" or "cdc" && Value.ValueKind == JsonValueKind.Object && Value.TryGetProperty(name, out var value)
            ? value
            : default;
}
