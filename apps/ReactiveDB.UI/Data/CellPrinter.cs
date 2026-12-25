// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Writes nested values as JSON-like text and stops at a length, so that a huge list costs no more than its visible part.</summary>
/// <param name="limit">Characters after which nothing more is formatted.</param>
internal sealed class CellPrinter(int limit)
{
    /// <summary>Largest nesting level rendered from a collection.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Text between elements.</summary>
    private const string Separator = ", ";

    /// <summary>Formatted text.</summary>
    private readonly StringBuilder _text = new();

    /// <summary>Gets a value indicating whether the limit was passed.</summary>
    private bool IsFull => _text.Length > limit;

    /// <inheritdoc/>
    public override string ToString() => _text.ToString();

    /// <summary>Appends a value.</summary>
    /// <param name="value">Current value.</param>
    /// <param name="depth">Current nesting.</param>
    internal void Append(object? value, int depth)
    {
        if (value is null)
        {
            _ = _text.Append("null");
        }
        else if (CellScalar.Text(value) is { } scalar)
        {
            AppendScalar(value, scalar, depth);
        }
        else if (depth == MaximumDepth)
        {
            _ = _text.Append('…');
        }
        else
        {
            AppendNested(value, depth);
        }
    }

    /// <summary>Appends a value that is not a collection. Everything except numbers and booleans is quoted inside a collection.</summary>
    /// <param name="value">Current value.</param>
    /// <param name="text">Its text.</param>
    /// <param name="depth">Current nesting.</param>
    private void AppendScalar(object value, string text, int depth)
    {
        if (depth == 0 || value is bool || CellText.IsNumeric(value))
        {
            _ = _text.Append(text);
        }
        else
        {
            AppendQuoted(text);
        }
    }

    /// <summary>Appends a collection or a wrapped value.</summary>
    /// <param name="value">Current value.</param>
    /// <param name="depth">Current nesting.</param>
    private void AppendNested(object value, int depth)
    {
        switch (value)
        {
            case AvroUnion union:
            {
                Append(union.Value, depth);
                break;
            }

            case OrcUnion union:
            {
                Append(union.Value, depth);
                break;
            }

            case Variant variant:
            {
                Append(variant.Value, depth);
                break;
            }

            case IEnumerable<KeyValuePair<string, object?>> fields:
            {
                AppendMap(fields, depth);
                break;
            }

            case IEnumerable<KeyValuePair<object, object?>> map:
            {
                AppendMap(map, depth);
                break;
            }

            case IDictionary dictionary:
            {
                AppendDictionary(dictionary, depth);
                break;
            }

            case Array { Rank: > 1 } array:
            {
                AppendList(NestedArray.From(array), depth);
                break;
            }

            default:
            {
                AppendList((IEnumerable)value, depth);
                break;
            }
        }
    }

    /// <summary>Appends named fields or map entries.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <param name="entries">Entries.</param>
    /// <param name="depth">Current nesting.</param>
    private void AppendMap<TKey>(IEnumerable<KeyValuePair<TKey, object?>> entries, int depth)
    {
        var separator = string.Empty;
        _ = _text.Append('{');
        foreach (var (key, item) in entries)
        {
            if (IsFull)
            {
                return;
            }

            _ = _text.Append(separator);
            AppendEntry(key, item, depth);
            separator = Separator;
        }

        _ = _text.Append('}');
    }

    /// <summary>Appends the entries of a provider dictionary, such as an hstore value.</summary>
    /// <param name="dictionary">Entries.</param>
    /// <param name="depth">Current nesting.</param>
    private void AppendDictionary(IDictionary dictionary, int depth)
    {
        var separator = string.Empty;
        _ = _text.Append('{');
        foreach (DictionaryEntry entry in dictionary)
        {
            if (IsFull)
            {
                return;
            }

            _ = _text.Append(separator);
            AppendEntry(entry.Key, entry.Value, depth);
            separator = Separator;
        }

        _ = _text.Append('}');
    }

    /// <summary>Appends a key and its value.</summary>
    /// <param name="key">Key.</param>
    /// <param name="item">Value.</param>
    /// <param name="depth">Nesting of the map.</param>
    private void AppendEntry(object? key, object? item, int depth)
    {
        Append(key, depth + 1);
        _ = _text.Append(": ");
        Append(item, depth + 1);
    }

    /// <summary>Appends list elements.</summary>
    /// <param name="list">Elements.</param>
    /// <param name="depth">Current nesting.</param>
    private void AppendList(IEnumerable list, int depth)
    {
        var separator = string.Empty;
        _ = _text.Append('[');
        foreach (var item in list)
        {
            if (IsFull)
            {
                return;
            }

            _ = _text.Append(separator);
            Append(item, depth + 1);
            separator = Separator;
        }

        _ = _text.Append(']');
    }

    /// <summary>Appends quoted text with the escapes of JSON.</summary>
    /// <param name="text">Text.</param>
    private void AppendQuoted(string text)
    {
        _ = _text.Append('"');
        foreach (var character in text)
        {
            if (IsFull)
            {
                return;
            }

            _ = character switch
            {
                '"' => _text.Append("\\\""),
                '\\' => _text.Append(@"\\"),
                '\n' => _text.Append("\\n"),
                '\r' => _text.Append("\\r"),
                '\t' => _text.Append("\\t"),
                _ => _text.Append(character),
            };
        }

        _ = _text.Append('"');
    }
}
