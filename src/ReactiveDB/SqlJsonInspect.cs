// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Inspects JSON documents.</summary>
/// <returns>Inspection result.</returns>
/// <exception cref="FormatException">Invalid input.</exception>
internal static class SqlJsonInspect
{
    /// <summary>Unsigned array length and positive integer type.</summary>
    private const string UnsignedType = "UBIGINT";

    /// <summary>Malformed path diagnostic.</summary>
    private const string InvalidPath = "Invalid JSON path.";

    /// <summary>Validation function name.</summary>
    private const string StructureFunction = "JSON_STRUCTURE";

    /// <summary>Validation name.</summary>
    private const string ValidFunction = "JSON_VALID";

    /// <summary>Argument count with a path.</summary>
    private const int WithPath = 2;

    /// <summary>Processes a JSON inspection operation.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">The name input.</param>
    /// <param name="args">The args input.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (SqlJsonEdit.IsFunction(name))
        {
            return SqlJsonEdit.Bind(name, args);
        }

        if (SqlJsonRead.IsFunction(name))
        {
            return SqlJsonRead.Bind(name, args);
        }

        if (!IsInspection(name))
        {
            return null;
        }

        if (args.Count < 1 || args.Count > (name is ValidFunction or StructureFunction ? 1 : WithPath))
        {
            throw new FormatException("Invalid JSON inspection argument count.");
        }

        var declaration = Declaration(name, args);
        return SqlDeclaredReader<T>.Bind(row => Inspect(name, args[0](row), args.Count == WithPath ? args[1](row) : "$", args.Count == WithPath), declaration);
    }

    /// <summary>Processes a JSON inspection operation.</summary>
    /// <param name="root">The root input.</param>
    /// <param name="path">The path input.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    internal static JsonElement? ResolvePath(JsonElement root, string path)
    {
        if (path.Length == 0 || path == "$")
        {
            return root;
        }

        if (path[0] == '/')
        {
            foreach (var part in path[1..].Split('/'))
            {
                var token = part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
                var next = Child(root, token);
                if (next is null)
                {
                    return null;
                }

                root = next.Value;
            }

            return root;
        }

        return Navigate(root, path);
    }

    /// <summary>Retains list dimensions for a list of paths.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="name">Inspection function.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Result type.</returns>
    private static string Declaration<T>(string name, List<Func<T, object?>> args)
    {
        var declaration = name switch
        {
            ValidFunction => "BOOLEAN",
            StructureFunction => "JSON",
            "JSON_TYPE" => "VARCHAR",
            _ => UnsignedType,
        };
        if (args.Count == WithPath && SqlCastReader<T>.TypeOf(args[1].Target) is { } pathType && pathType.EndsWith("[]", StringComparison.Ordinal))
        {
            declaration += "[]";
        }

        return declaration;
    }

    /// <summary>Processes a JSON inspection operation.</summary>
    /// <param name="name">The name input.</param>
    /// <param name="source">The source input.</param>
    /// <param name="path">The path input.</param>
    /// <param name="explicitPath">The explicitPath input.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    private static object? Inspect(string name, object? source, object? path, bool explicitPath)
    {
        if (source is null || (explicitPath && path is null))
        {
            return null;
        }

        var json = Convert.ToString(source, CultureInfo.InvariantCulture)!;
        if (name == ValidFunction)
        {
            return IsValid(json);
        }

        using var document = SqlJsonText.Parse(json);
        return name == StructureFunction ? SqlJsonSchema.Infer(document.RootElement).ToJsonString() : Read(document.RootElement, path!);

        object? Read(JsonElement root, object selectedPath)
        {
            if (selectedPath is System.Collections.IEnumerable paths && selectedPath is not string)
            {
                var results = new List<object?>();
                foreach (var item in paths)
                {
                    results.Add(item is null ? null : Read(root, item));
                }

                return results.ToArray();
            }

            var value = ResolvePath(root, Convert.ToString(selectedPath, CultureInfo.InvariantCulture)!);
            if (value is null)
            {
                return null;
            }

            var element = value.Value;
            if (name == "JSON_ARRAY_LENGTH")
            {
                return element.ValueKind == JsonValueKind.Array ? (ulong)element.GetArrayLength() : 0UL;
            }

            return TypeName(element);
        }
    }

    /// <summary>Reports a JSON type.</summary>
    /// <param name="element">JSON element.</param>
    /// <returns>Type name.</returns>
    private static string TypeName(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            return "OBJECT";
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            return "ARRAY";
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return "VARCHAR";
        }

        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return "BOOLEAN";
        }

        return element.ValueKind == JsonValueKind.Null ? "NULL" : NumericType(element);
    }

    /// <summary>Reports a numeric type.</summary>
    /// <param name="element">JSON number.</param>
    /// <returns>Numeric type name.</returns>
    private static string NumericType(JsonElement element)
    {
        if (element.TryGetInt64(out var integer))
        {
            return integer < 0 ? "BIGINT" : UnsignedType;
        }

        return element.TryGetUInt64(out _) ? UnsignedType : "DOUBLE";
    }

    /// <summary>Processes a JSON inspection operation.</summary>
    /// <param name="root">The root input.</param>
    /// <param name="path">The path input.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    private static JsonElement? Navigate(JsonElement root, string path)
    {
        var offset = path[0] == '$' ? 1 : 0;
        while (offset < path.Length)
        {
            if (path[offset] == '.')
            {
                offset++;
                if (offset == path.Length)
                {
                    throw new FormatException(InvalidPath);
                }
            }

            var token = Token(root, path, ref offset);
            var next = Child(root, token);
            if (next is null)
            {
                return null;
            }

            root = next.Value;
        }

        return root;
    }

    /// <summary>Processes a JSON inspection operation.</summary>
    /// <param name="root">The root input.</param>
    /// <param name="path">The path input.</param>
    /// <param name="offset">The offset input.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    private static string Token(JsonElement root, string path, ref int offset)
    {
        string token;
        if (path[offset] == '[')
        {
            var end = path.IndexOf(']', offset);
            if (end < 0)
            {
                throw new FormatException(InvalidPath);
            }

            token = path[(offset + 1)..end];
            if (path.StartsWith('$'))
            {
                ValidateIndex(token);
            }

            if (IsBackward(root, token, out var backward))
            {
                token = (root.GetArrayLength() + backward).ToString(CultureInfo.InvariantCulture);
            }

            offset = end + 1;
        }
        else if (offset < path.Length && path[offset] == '"')
        {
            token = QuotedToken(path, ref offset);
        }
        else
        {
            var start = offset;
            while (offset < path.Length && path[offset] != '.' && path[offset] != '[')
            {
                offset++;
            }

            token = path[start..offset];
        }

        return token;
    }

    /// <summary>Validates a bracketed numeric index.</summary>
    /// <param name="token">Array index.</param>
    /// <exception cref="FormatException">Malformed index.</exception>
    private static void ValidateIndex(string token)
    {
        var digits = token.StartsWith("#-", StringComparison.Ordinal) ? token.AsSpan("#-".Length) : token.AsSpan();
        if (!uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw new FormatException("Invalid JSON array index.");
        }
    }

    /// <summary>Decodes a quoted JSONPath member.</summary>
    /// <param name="path">Selection path.</param>
    /// <param name="offset">Position of the opening quote.</param>
    /// <returns>Decoded property name.</returns>
    /// <exception cref="FormatException">Unterminated member.</exception>
    private static string QuotedToken(string path, ref int offset)
    {
        var end = offset + 1;
        while (end < path.Length && path[end] != '"')
        {
            if (path[end] == '\\')
            {
                end++;
            }

            end++;
        }

        if (end >= path.Length)
        {
            throw new FormatException(InvalidPath);
        }

        using var quoted = SqlJsonText.Parse(path[offset..(end + 1)]);
        offset = end + 1;
        return quoted.RootElement.GetString()!;
    }

    /// <summary>Checks the syntax of a document.</summary>
    /// <param name="json">JSON text.</param>
    /// <returns>Whether the text is JSON.</returns>
    private static bool IsValid(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return true;
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Checks reverse array indexing.</summary>
    /// <param name="root">Container.</param>
    /// <param name="token">Index.</param>
    /// <param name="backward">Reverse index.</param>
    /// <returns>Whether the index is relative.</returns>
    private static bool IsBackward(JsonElement root, string token, out int backward)
    {
        backward = 0;
        return token.StartsWith('#') && int.TryParse(token.AsSpan(1), out backward) && root.ValueKind == JsonValueKind.Array;
    }

    /// <summary>Processes a JSON inspection operation.</summary>
    /// <param name="value">The value input.</param>
    /// <param name="token">The token input.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid input.</exception>
    private static JsonElement? Child(JsonElement value, string token) => value.ValueKind switch
    {
        JsonValueKind.Object => value.TryGetProperty(token, out var property) ? property : null,
        JsonValueKind.Array => int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < value.GetArrayLength() ? value[index] : null,
        _ => null,
    };

    /// <summary>Recognizes inspection functions.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether supported.</returns>
    private static bool IsInspection(string name) => name is ValidFunction or StructureFunction or "JSON_TYPE" or "JSON_ARRAY_LENGTH";
}
