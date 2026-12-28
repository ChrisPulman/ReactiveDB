// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReactiveDB;

/// <summary>Parses SQL JSON arguments and reports malformed text as SQL format errors.</summary>
internal static class SqlJsonText
{
    /// <summary>Message used for malformed JSON arguments.</summary>
    private const string InvalidDocument = "Invalid JSON document.";

    /// <summary>Parses an owned read-only document.</summary>
    /// <param name="json">JSON text.</param>
    /// <returns>The parsed document, owned by the caller.</returns>
    /// <exception cref="FormatException">The text is not valid JSON, or a string in it is not Unicode text.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static JsonDocument Parse(string json) => Parse(json, default);

    /// <summary>Parses an owned read-only document.</summary>
    /// <param name="json">JSON text.</param>
    /// <param name="options">Limits of the document.</param>
    /// <returns>The parsed document, owned by the caller.</returns>
    /// <exception cref="FormatException">The text is not valid JSON, or a string in it is not Unicode text.</exception>
    internal static JsonDocument Parse(string json, JsonDocumentOptions options)
    {
        try
        {
            JsonSurrogates.Validate(json);
            return JsonDocument.Parse(json, options);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new FormatException(InvalidDocument, exception);
        }
    }

    /// <summary>Parses a mutable node tree.</summary>
    /// <param name="json">JSON text.</param>
    /// <returns>The parsed node, or null for the JSON null literal.</returns>
    /// <exception cref="FormatException">The text is not valid JSON, or a string in it is not Unicode text.</exception>
    internal static JsonNode? ParseNode(string json)
    {
        try
        {
            JsonSurrogates.Validate(json);
            return JsonNode.Parse(json);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new FormatException(InvalidDocument, exception);
        }
    }
}
