// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Reads optional members of a plan in JSON.</summary>
internal static class PlanJson
{
    /// <summary>Reads a plan. The limit for nested values keeps a very deep plan from using up the stack, so only its text is shown.</summary>
    /// <param name="json">Text of the server.</param>
    /// <param name="read">Reads the steps.</param>
    /// <returns>The plan, which has no steps when they are nested too deeply.</returns>
    internal static PlanResult Read(string json, Func<JsonElement, PlanResult> read)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return read(document.RootElement);
        }
        catch (JsonException)
        {
            return new([], json) { Note = "This plan has too many nested steps for a list. Choose \"Show source text\" to read it." };
        }
    }

    /// <summary>Reads a text or a list of texts.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <returns>The text, with commas between the entries of a list, or null.</returns>
    internal static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind is not JsonValueKind.Array)
        {
            return value.ToString();
        }

        var parts = new List<string>(value.GetArrayLength());
        foreach (var entry in value.EnumerateArray())
        {
            parts.Add(entry.ToString());
        }

        return string.Join(", ", parts);
    }

    /// <summary>Reads the first text of several members.</summary>
    /// <param name="element">Object.</param>
    /// <param name="names">Members in order of preference.</param>
    /// <returns>The text, or null when every member is missing.</returns>
    internal static string? First(JsonElement element, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (Text(element, name) is { } text)
            {
                return text;
            }
        }

        return null;
    }

    /// <summary>Reads a number with a usual value.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <param name="usual">Number for a missing member.</param>
    /// <returns>The number.</returns>
    internal static double Number(JsonElement element, string name, double usual) => Number(element, name) ?? usual;

    /// <summary>Reads a number that can be stored as text.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <returns>The number, or null.</returns>
    internal static double? Number(JsonElement element, string name) =>
        double.TryParse(Text(element, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}
