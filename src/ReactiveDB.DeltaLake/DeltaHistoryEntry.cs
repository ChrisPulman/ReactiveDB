// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Collects the actions and optional commit information for one Delta version.</summary>
/// <param name="version">Commit version.</param>
internal sealed class DeltaHistoryEntry(long version)
{
    /// <summary>Number of valid action envelopes.</summary>
    private long _count;

    /// <summary>Number of add actions.</summary>
    private long _addedFiles;

    /// <summary>Number of remove actions.</summary>
    private long _removedFiles;

    /// <summary>Number of change data actions.</summary>
    private long _changeFiles;

    /// <summary>Detached commit information when supplied.</summary>
    private JsonElement? _info;

    /// <summary>Validates and accumulates one borrowed JSON line.</summary>
    /// <param name="utf8">Complete UTF-8 action envelope.</param>
    /// <param name="captureAction">Whether to return a detached action.</param>
    /// <returns>The detached action, or null for summary-only reads.</returns>
    /// <exception cref="JsonException">The JSON is malformed.</exception>
    /// <exception cref="FormatException">The action envelope or commit information is invalid.</exception>
    /// <exception cref="OverflowException">The action count exceeds its supported range.</exception>
    internal DeltaLakeAction? Append(ReadOnlyMemory<byte> utf8, bool captureAction)
    {
        if (!System.Text.Unicode.Utf8.IsValid(utf8.Span))
        {
            throw new JsonException("A Delta action must contain valid UTF-8.");
        }

        var reader = new Utf8JsonReader(utf8.Span);
        var name = ReadName(ref reader);
        var isInfo = name == "commitInfo";
        if (isInfo && _info.HasValue)
        {
            throw new FormatException("A Delta commit cannot contain multiple commitInfo actions.");
        }

        var value = ReadPayload(ref reader, captureAction || isInfo);
        var ordinal = _count;
        _count = checked(_count + 1);
        switch (name)
        {
            case "add":
            {
                _addedFiles++;
                break;
            }

            case "remove":
            {
                _removedFiles++;
                break;
            }

            case "cdc":
            {
                _changeFiles++;
                break;
            }

            case "commitInfo":
            {
                _info = value;
                break;
            }
        }

        return captureAction ? new(version, ordinal, name, value) : null;
    }

    /// <summary>Completes a nonempty commit summary.</summary>
    /// <returns>The detached commit summary.</returns>
    /// <exception cref="FormatException">The commit contains no actions.</exception>
    internal DeltaLakeCommit Finish()
    {
        ValidateNotEmpty();
        return new(version, _count, _addedFiles, _removedFiles, _changeFiles, _info);
    }

    /// <summary>Rejects an empty or whitespace-only commit.</summary>
    /// <exception cref="FormatException">The version has no actions.</exception>
    internal void ValidateNotEmpty()
    {
        if (_count == 0)
        {
            throw new FormatException("A Delta commit cannot be empty.");
        }
    }

    /// <summary>Reads the action key without allocating strings for common file actions.</summary>
    /// <param name="reader">UTF-8 reader positioned before the envelope.</param>
    /// <returns>Validated action name.</returns>
    /// <exception cref="FormatException">The envelope is missing or has no action name.</exception>
    private static string ReadName(ref Utf8JsonReader reader)
    {
        _ = reader.Read();
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new FormatException("A Delta action must be an object.");
        }

        _ = reader.Read();
        if (reader.TokenType != JsonTokenType.PropertyName)
        {
            throw new FormatException("A Delta action must contain one key.");
        }

        if (reader.ValueTextEquals("add"u8))
        {
            return "add";
        }

        if (reader.ValueTextEquals("remove"u8))
        {
            return "remove";
        }

        if (reader.ValueTextEquals("cdc"u8))
        {
            return "cdc";
        }

        var name = reader.GetString();
        return string.IsNullOrWhiteSpace(name) ? throw new FormatException("A Delta action name cannot be blank.") : name;
    }

    /// <summary>Skips unneeded payloads and checks that the envelope contains exactly one action.</summary>
    /// <param name="reader">Reader positioned at the property name.</param>
    /// <param name="capture">Whether to retain a detached payload.</param>
    /// <returns>The detached object or a default element for skipped actions.</returns>
    /// <exception cref="FormatException">The action payload or wrapper is invalid.</exception>
    private static JsonElement ReadPayload(ref Utf8JsonReader reader, bool capture)
    {
        _ = reader.Read();
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new FormatException("A Delta action requires an object payload.");
        }

        JsonElement value = default;
        if (capture)
        {
            value = JsonElement.ParseValue(ref reader);
        }
        else
        {
            reader.Skip();
        }

        _ = reader.Read();
        if (reader.TokenType != JsonTokenType.EndObject)
        {
            throw new FormatException("A Delta envelope cannot contain multiple actions.");
        }

        _ = reader.Read();
        return value;
    }
}
