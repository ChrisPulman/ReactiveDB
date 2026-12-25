// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Finds out which values and lists some documents contain.</summary>
internal sealed class JsonShape
{
    /// <summary>Deepest object whose values are listed.</summary>
    private const int MaximumDepth = 6;

    /// <summary>Largest number of listed values.</summary>
    private const int MaximumValues = 300;

    /// <summary>Largest number of read elements of a list.</summary>
    private const int MaximumElements = 100;

    /// <summary>Limits of the reader.</summary>
    private static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Gets the places of single values, and whether every value there is a number.</summary>
    internal OrderedDictionary<string, bool> Values { get; } = [];

    /// <summary>Gets the places of lists.</summary>
    internal List<string> Lists { get; } = [];

    /// <summary>Reads documents.</summary>
    /// <param name="documents">JSON texts. Invalid ones are left out.</param>
    /// <param name="list">Place of the list whose elements are read, or an empty string for the documents themselves.</param>
    /// <returns>What the documents contain.</returns>
    internal static JsonShape Read(IReadOnlyList<string> documents, string list = "")
    {
        var shape = new JsonShape();
        foreach (var text in documents)
        {
            try
            {
                using var document = JsonDocument.Parse(text, Options);
                shape.Read(document.RootElement, list);
            }
            catch (JsonException)
            {
                // A text that is no document has no values.
            }
        }

        return shape;
    }

    /// <summary>Finds a list.</summary>
    /// <param name="element">Object that contains it.</param>
    /// <param name="path">Place of the object.</param>
    /// <param name="wanted">Place of the list.</param>
    /// <returns>The list, or null.</returns>
    private static JsonElement? Find(JsonElement element, string path, string wanted)
    {
        if (path == wanted)
        {
            return element;
        }

        if (element.ValueKind is not JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            var place = JsonPaths.Add(path, property.Name);
            if ((place == wanted || wanted.StartsWith($"{place}.", StringComparison.Ordinal)) && Find(property.Value, place, wanted) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Reads one document.</summary>
    /// <param name="root">Document.</param>
    /// <param name="list">Place of the list, or an empty string.</param>
    private void Read(JsonElement root, string list)
    {
        if (list.Length == 0)
        {
            Add(root, JsonPaths.Root, 0);
            return;
        }

        if (Find(root, JsonPaths.Root, list) is not { ValueKind: JsonValueKind.Array } items)
        {
            return;
        }

        var count = 0;
        foreach (var item in items.EnumerateArray())
        {
            Add(item, JsonPaths.Root, 0);
            count++;
            if (count == MaximumElements)
            {
                return;
            }
        }
    }

    /// <summary>Lists the values of an element.</summary>
    /// <param name="element">Element.</param>
    /// <param name="path">Place of the element.</param>
    /// <param name="depth">Number of objects around it.</param>
    private void Add(JsonElement element, string path, int depth)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object when depth < MaximumDepth:
            {
                foreach (var property in element.EnumerateObject())
                {
                    // Quotes within names cannot be written in the paths of every source.
                    if (!property.Name.AsSpan().ContainsAny('"', '\\') && property.Name.Length != 0)
                    {
                        Add(property.Value, JsonPaths.Add(path, property.Name), depth + 1);
                    }
                }

                break;
            }

            case JsonValueKind.Array when !Lists.Contains(path):
            {
                Lists.Add(path);
                break;
            }

            case JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False when Values.Count < MaximumValues:
            {
                Values[path] = (!Values.TryGetValue(path, out var isNumber) || isNumber) && element.ValueKind is JsonValueKind.Number;
                break;
            }

            default:
            {
                break;
            }
        }
    }
}
