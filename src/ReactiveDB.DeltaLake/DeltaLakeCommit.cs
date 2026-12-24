// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Describes the actions and optional commit information in a Delta Lake version.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Version}, ActionCount = {ActionCount}")]
public sealed class DeltaLakeCommit
{
    /// <summary>Initializes a new instance of the <see cref="DeltaLakeCommit"/> class.</summary>
    /// <param name="version">Log version.</param>
    /// <param name="actionCount">Number of actions in the log.</param>
    /// <param name="addedFiles">Number of add actions.</param>
    /// <param name="removedFiles">Number of remove actions.</param>
    /// <param name="changeFiles">Number of change data file actions.</param>
    /// <param name="info">Detached optional commit information.</param>
    internal DeltaLakeCommit(long version, long actionCount, long addedFiles, long removedFiles, long changeFiles, JsonElement? info)
    {
        Version = version;
        ActionCount = actionCount;
        AddedFiles = addedFiles;
        RemovedFiles = removedFiles;
        ChangeFiles = changeFiles;
        Info = info;
    }

    /// <summary>Gets the log version.</summary>
    public long Version { get; }

    /// <summary>Gets the number of actions in the commit.</summary>
    public long ActionCount { get; }

    /// <summary>Gets the number of add actions.</summary>
    public long AddedFiles { get; }

    /// <summary>Gets the number of remove actions.</summary>
    public long RemovedFiles { get; }

    /// <summary>Gets the number of change data file actions.</summary>
    public long ChangeFiles { get; }

    /// <summary>Gets the detached commit information object when present.</summary>
    public JsonElement? Info { get; }

    /// <summary>Gets the operation name when it is a string.</summary>
    public string? Operation => Text("operation");

    /// <summary>Gets the user name when it is a string.</summary>
    public string? UserName => Text("userName");

    /// <summary>Gets the user identifier when it is a string.</summary>
    public string? UserId => Text("userId");

    /// <summary>Gets user metadata when it is a string.</summary>
    public string? UserMetadata => Text("userMetadata");

    /// <summary>Gets engine information when it is a string.</summary>
    public string? EngineInfo => Text("engineInfo");

    /// <summary>Gets the isolation level when it is a string.</summary>
    public string? IsolationLevel => Text("isolationLevel");

    /// <summary>Gets the timestamp when it is a signed 64-bit integer.</summary>
    public long? Timestamp => Integer("timestamp");

    /// <summary>Gets the in-commit timestamp when it is a signed 64-bit integer.</summary>
    public long? InCommitTimestamp => Integer("inCommitTimestamp");

    /// <summary>Gets the read version when it is a signed 64-bit integer.</summary>
    public long? ReadVersion => Integer("readVersion");

    /// <summary>Gets the blind-append flag when it is a boolean.</summary>
    public bool? IsBlindAppend => Property("isBlindAppend")?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>Gets operation parameters when they are a JSON object.</summary>
    public JsonElement? OperationParameters => Object("operationParameters");

    /// <summary>Gets operation metrics when they are a JSON object.</summary>
    public JsonElement? OperationMetrics => Object("operationMetrics");

    /// <summary>Reads an optional string-valued commit property.</summary>
    /// <param name="name">Property name.</param>
    /// <returns>The string value or null.</returns>
    private string? Text(string name) => Property(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    /// <summary>Reads an optional signed 64-bit commit property.</summary>
    /// <param name="name">Property name.</param>
    /// <returns>The integer value or null.</returns>
    private long? Integer(string name) => Property(name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var result) ? result : null;

    /// <summary>Reads an optional object-valued commit property.</summary>
    /// <param name="name">Property name.</param>
    /// <returns>The detached JSON object or null.</returns>
    private JsonElement? Object(string name) => Property(name) is { ValueKind: JsonValueKind.Object } value ? value : null;

    /// <summary>Finds a property in the optional commit information object.</summary>
    /// <param name="name">Property name.</param>
    /// <returns>The property value or null.</returns>
    private JsonElement? Property(string name) =>
        Info is { ValueKind: JsonValueKind.Object } info && info.TryGetProperty(name, out var value) ? value : null;
}
