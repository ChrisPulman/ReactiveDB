// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads optional members of metadata written by other programs.</summary>
internal static class JsonRead
{
    /// <summary>Reads text, or the text of a number or a flag.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <returns>The text, or an empty string when the member is missing.</returns>
    internal static string Text(JsonElement element, string name) => Member(element, name) is { } value ? Text(value) : string.Empty;

    /// <summary>Writes any value as text.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text without quotes, or JSON for objects and arrays.</returns>
    internal static string Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => value.GetRawText(),
    };

    /// <summary>Reads a whole number, which some writers store as text.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <returns>The number, or null when the member is missing or something else.</returns>
    internal static long? Number(JsonElement element, string name) => Member(element, name) switch
    {
        { ValueKind: JsonValueKind.Number } value when value.TryGetInt64(out var number) => number,
        { ValueKind: JsonValueKind.String } value when long.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    /// <summary>Reads a time in milliseconds since 1970.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <returns>The time, or null when the member is missing or out of range.</returns>
    internal static DateTimeOffset? Time(JsonElement element, string name) =>
        Number(element, name) is { } value && value > DateTimeOffset.MinValue.ToUnixTimeMilliseconds() && value < DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? DateTimeOffset.FromUnixTimeMilliseconds(value)
            : null;

    /// <summary>Lists the members of an object.</summary>
    /// <param name="element">Object that holds it.</param>
    /// <param name="name">Member.</param>
    /// <returns>Names and values, or none when the member is missing.</returns>
    internal static IEnumerable<JsonProperty> Members(JsonElement element, string name) =>
        Member(element, name) is { ValueKind: JsonValueKind.Object } value ? value.EnumerateObject() : Enumerable.Empty<JsonProperty>();

    /// <summary>Lists the members of an object with their values as text.</summary>
    /// <param name="element">Object that holds it.</param>
    /// <param name="name">Member.</param>
    /// <param name="missing">Text for null.</param>
    /// <returns>Names and values, or none when the member is missing.</returns>
    internal static List<(string Name, string Value)> Pairs(JsonElement element, string name, string missing = "")
    {
        var pairs = new List<(string Name, string Value)>();
        foreach (var member in Members(element, name))
        {
            pairs.Add((member.Name, member.Value.ValueKind is JsonValueKind.Null ? missing : Text(member.Value)));
        }

        return pairs;
    }

    /// <summary>Lists the items of an array as text.</summary>
    /// <param name="element">Object that holds it.</param>
    /// <param name="name">Member.</param>
    /// <returns>Items, or none when the member is missing.</returns>
    internal static List<string> Texts(JsonElement element, string name)
    {
        var texts = new List<string>();
        foreach (var item in Items(element, name))
        {
            texts.Add(Text(item));
        }

        return texts;
    }

    /// <summary>Lists the items of an array.</summary>
    /// <param name="element">Object that holds it.</param>
    /// <param name="name">Member.</param>
    /// <returns>Items, or none when the member is missing.</returns>
    internal static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        Member(element, name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : Enumerable.Empty<JsonElement>();

    /// <summary>Reads a member.</summary>
    /// <param name="element">Object.</param>
    /// <param name="name">Member.</param>
    /// <returns>Its value, or null when it is missing.</returns>
    internal static JsonElement? Member(JsonElement element, string name) =>
        element.ValueKind is JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;
}
