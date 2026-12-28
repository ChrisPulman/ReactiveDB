// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReactiveDB;

/// <summary>Edits immutable JSON documents.</summary>
internal static class SqlJsonEdit
{
    /// <summary>Insert operation.</summary>
    private const string Insert = "JSON_INSERT";

    /// <summary>Replace operation.</summary>
    private const string Replace = "JSON_REPLACE";

    /// <summary>Invalid path diagnostic.</summary>
    private const string InvalidPath = "Invalid JSON editing path.";

    /// <summary>Value argument position.</summary>
    private const int ValueIndex = 2;

    /// <summary>Maximum editing path depth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Editing argument count.</summary>
    private const int EditCount = 3;

    /// <summary>Preserves readable JSON escaping.</summary>
    private static readonly JsonSerializerOptions OutputOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Recognizes editing functions.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool IsFunction(string name) => name is "JSON_SET" or Insert or Replace or "JSON_REMOVE";

    /// <summary>Binds an editing operation.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Evaluator.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        var remove = name == "JSON_REMOVE";
        if (args.Count != (remove ? ValueIndex : EditCount))
        {
            throw new FormatException("Invalid JSON editing argument count.");
        }

        Func<T, object?> read = row =>
        {
            var source = args[0](row);
            var path = args[1](row);
            var value = remove ? "null" : args[ValueIndex](row);
            return source is null || path is null || value is null ? null : Edit(name, source, path, value, remove);
        };
        return SqlDeclaredReader<T>.Bind(read, "JSON");
    }

    /// <summary>Applies an edit.</summary>
    /// <param name="name">Operation.</param>
    /// <param name="source">Document.</param>
    /// <param name="pathValue">Path.</param>
    /// <param name="value">Replacement.</param>
    /// <param name="remove">Whether removing.</param>
    /// <returns>JSON result.</returns>
    /// <exception cref="FormatException">Missing parent.</exception>
    private static string? Edit(string name, object source, object pathValue, object value, bool remove)
    {
        var path = Convert.ToString(pathValue, CultureInfo.InvariantCulture)!;
        var tokens = Parse(path);
        ValidateDepth(tokens);
        var root = SqlJsonText.ParseNode(Convert.ToString(source, CultureInfo.InvariantCulture)!);
        var replacement = Replacement(value, remove);
        if (tokens.Count == 0)
        {
            var result = (name == Insert ? root : replacement)?.ToJsonString(OutputOptions) ?? "null";
            return remove ? null : result;
        }

        Apply(root, tokens, 0, name, replacement, remove);
        var output = root?.ToJsonString(OutputOptions) ?? "null";
        return output;
    }

    /// <summary>Mutates a destination.</summary>
    /// <param name="parent">Container.</param>
    /// <param name="token">Destination.</param>
    /// <param name="name">Operation.</param>
    /// <param name="replacement">Value.</param>
    /// <param name="remove">Whether removing.</param>
    /// <exception cref="FormatException">Sparse insertion.</exception>
    private static void Mutate(JsonNode? parent, string token, string name, JsonNode? replacement, bool remove)
    {
        if (token.StartsWith('[') && parent is JsonObject)
        {
            return;
        }

        if (parent is JsonObject obj)
        {
            var exists = obj.ContainsKey(token);
            if (remove)
            {
                _ = obj.Remove(token);
            }
            else if ((exists && name != Insert) || (!exists && name != Replace))
            {
                obj[token] = replacement;
            }
        }
        else if (parent is JsonArray array)
        {
            MutateArray(array, token, name, replacement, remove);
        }
    }

    /// <summary>Decodes a JSON pointer.</summary>
    /// <param name="path">Pointer.</param>
    /// <returns>Tokens.</returns>
    /// <exception cref="FormatException">Invalid escape.</exception>
    private static List<string> Pointer(string path)
    {
        var result = new List<string>();
        foreach (var part in path[1..].Split('/'))
        {
            ValidateEscape(part);
            result.Add(part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal));
        }

        return result;
    }

    /// <summary>Validates pointer escapes.</summary>
    /// <param name="part">Token.</param>
    /// <exception cref="FormatException">Invalid escape.</exception>
    private static void ValidateEscape(string part)
    {
        for (var index = 0; index < part.Length; index++)
        {
            if (part[index] != '~')
            {
                continue;
            }

            index++;
            if (index == part.Length || (part[index] != '0' && part[index] != '1'))
            {
                throw new FormatException("Invalid JSON pointer escape.");
            }
        }
    }

    /// <summary>Reads a member token.</summary>
    /// <param name="path">Path.</param>
    /// <param name="offset">Cursor.</param>
    /// <returns>Member name.</returns>
    /// <exception cref="FormatException">Unterminated member.</exception>
    private static string Member(string path, ref int offset)
    {
        offset++;
        var start = offset;
        var quoted = ReadQuoted(path, ref offset);
        while (!quoted && offset < path.Length && path[offset] != '.' && path[offset] != '[')
        {
            offset++;
        }

        var member = path[start..offset];
        if (member.StartsWith('"'))
        {
            member = SqlJsonText.ParseNode(member)!.GetValue<string>();
        }

        return member;
    }

    /// <summary>Mutates an array position.</summary>
    /// <param name="array">Container.</param>
    /// <param name="token">Destination.</param>
    /// <param name="name">Operation.</param>
    /// <param name="replacement">Value.</param>
    /// <param name="remove">Whether removing.</param>
    /// <exception cref="FormatException">Sparse insertion.</exception>
    private static void MutateArray(JsonArray array, string token, string name, JsonNode? replacement, bool remove)
    {
        var index = Index(token, array.Count);
        if (index >= 0 && index < array.Count)
        {
            if (remove)
            {
                array.RemoveAt(index);
            }
            else if (name != Insert)
            {
                array[index] = replacement;
            }

            return;
        }

        if (remove || name == Replace)
        {
            return;
        }

        if (index != array.Count)
        {
            return;
        }

        array.Add(replacement);
    }

    /// <summary>Reads a child.</summary>
    /// <param name="node">Container.</param>
    /// <param name="token">Member.</param>
    /// <returns>Child.</returns>
    private static JsonNode? Child(JsonNode? node, string token)
    {
        if (token.StartsWith('[') && node is JsonObject)
        {
            return null;
        }

        if (node is JsonObject obj)
        {
            return obj[token];
        }

        if (node is JsonArray array)
        {
            var index = Index(token, array.Count);
            return index >= 0 && index < array.Count ? array[index] : null;
        }

        return null;
    }

    /// <summary>Resolves an index.</summary>
    /// <param name="token">Position.</param>
    /// <param name="count">Length.</param>
    /// <returns>Index.</returns>
    private static int Index(string token, int count)
    {
        token = token.TrimStart('[');
        if (token is "#" or "-")
        {
            return count;
        }

        var reverse = token.StartsWith('#') || token.StartsWith('-');
        var digits = token.TrimStart('#', '-');
        if (!ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value > int.MaxValue)
        {
            return -1;
        }

        return reverse ? count - (int)value : (int)value;
    }

    /// <summary>Parses a destination.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Tokens.</returns>
    /// <exception cref="FormatException">Invalid path.</exception>
    private static List<string> Parse(string path)
    {
        if (path.StartsWith('/'))
        {
            return Pointer(path);
        }

        if (path.Length == 0)
        {
            return [];
        }

        if (!path.StartsWith('$'))
        {
            return [path];
        }

        var result = new List<string>();
        var offset = 1;
        while (offset < path.Length)
        {
            var token = Token(path, ref offset);
            if (token.Length == 0 || token.Contains('*'))
            {
                throw new FormatException("JSON editing requires a single location.");
            }

            result.Add(token);
        }

        return result;
    }

    /// <summary>Reads a path token.</summary>
    /// <param name="path">Path.</param>
    /// <param name="offset">Cursor.</param>
    /// <returns>Token.</returns>
    /// <exception cref="FormatException">Invalid token.</exception>
    private static string Token(string path, ref int offset)
    {
        if (path[offset] == '.')
        {
            return Member(path, ref offset);
        }

        if (path[offset] != '[')
        {
            throw new FormatException(InvalidPath);
        }

        var end = path.IndexOf(']', offset);
        if (end < 0)
        {
            throw new FormatException(InvalidPath);
        }

        var token = path[(offset + 1)..end];
        var digits = token.StartsWith("#-", StringComparison.Ordinal) ? token[ValueIndex..] : token.TrimStart('-');
        if (token != "#" && !ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw new FormatException("Invalid JSON editing index.");
        }

        offset = end + 1;
        return $"[{token}";
    }

    /// <summary>Reads a quoted member when present.</summary>
    /// <param name="path">Path.</param>
    /// <param name="offset">Cursor.</param>
    /// <returns>Whether quoted.</returns>
    /// <exception cref="FormatException">Unterminated quote.</exception>
    private static bool ReadQuoted(string path, ref int offset)
    {
        var quoted = offset < path.Length && path[offset] == '"';
        if (quoted)
        {
            offset++;
            while (offset < path.Length && path[offset] != '"')
            {
                if (path[offset] == '\\')
                {
                    offset++;
                }

                offset++;
            }

            if (offset == path.Length)
            {
                throw new FormatException("Unterminated JSON member.");
            }

            offset++;
        }

        return quoted;
    }

    /// <summary>Parses the replacement value.</summary>
    /// <param name="value">Replacement argument.</param>
    /// <param name="remove">Whether removing.</param>
    /// <returns>Parsed replacement node.</returns>
    private static JsonNode? Replacement(object value, bool remove) =>
        remove ? null : SqlJsonText.ParseNode(Convert.ToString(value, CultureInfo.InvariantCulture)!);

    /// <summary>Applies nested edits while preserving scalar parents.</summary>
    /// <param name="parent">Container.</param>
    /// <param name="tokens">Path.</param>
    /// <param name="offset">Position.</param>
    /// <param name="name">Operation.</param>
    /// <param name="replacement">Value.</param>
    /// <param name="remove">Whether removing.</param>
    private static void Apply(JsonNode? parent, List<string> tokens, int offset, string name, JsonNode? replacement, bool remove)
    {
        if (offset == tokens.Count - 1)
        {
            Mutate(parent, tokens[offset], name, replacement, remove);
            return;
        }

        var child = Child(parent, tokens[offset]);
        if (child is not null)
        {
            Apply(child, tokens, offset + 1, name, replacement, remove);
            return;
        }

        if (remove || name == Replace || parent is not (JsonObject or JsonArray))
        {
            return;
        }

        var next = tokens[offset + 1];
        var created = Container(next);
        Apply(created, tokens, offset + 1, name, replacement, remove);
        if (created is JsonArray array && array.Count == 0)
        {
            return;
        }

        Mutate(parent, tokens[offset], Insert, created, false);
    }

    /// <summary>Creates a missing container.</summary>
    /// <param name="token">Next path token.</param>
    /// <returns>Container.</returns>
    private static JsonNode Container(string token) =>
        token.StartsWith('[') ? new JsonArray() : new JsonObject();

    /// <summary>Bounds recursive editing work.</summary>
    /// <param name="tokens">Parsed path.</param>
    /// <exception cref="FormatException">Path is too deep.</exception>
    private static void ValidateDepth(List<string> tokens)
    {
        if (tokens.Count > MaximumDepth)
        {
            throw new FormatException("JSON editing path exceeds the maximum depth of 64.");
        }
    }
}
