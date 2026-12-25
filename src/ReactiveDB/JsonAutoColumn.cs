// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Freezes a sampled column conversion without lossy numeric coercion.</summary>
/// <param name="name">Column identity.</param>
internal sealed class JsonAutoColumn(string name)
{
    /// <summary>Decimal category.</summary>
    private const string DecimalKind = "decimal";

    /// <summary>Integer category.</summary>
    private const string IntegerKind = "integer";

    /// <summary>Boolean category.</summary>
    private const string BooleanKind = "boolean";

    /// <summary>Text category.</summary>
    private const string TextKind = "string";

    /// <summary>Sampled primitive category, or JSON for incompatible values.</summary>
    private string _kind = "null";

    /// <summary>Maximum decimal scale of the sampled values.</summary>
    private int _scale;

    /// <summary>Merges a sampled value into the column category.</summary>
    /// <param name="value">Sample value.</param>
    internal void Observe(object? value)
    {
        var kind = Kind(value);
        if (kind == "null")
        {
            return;
        }

        if (value is decimal number)
        {
            _scale = Math.Max(_scale, number.Scale);
        }

        if (_kind == "null")
        {
            _kind = kind;
        }
        else if (_kind != kind)
        {
            _kind = (_kind is IntegerKind or DecimalKind) && (kind is IntegerKind or DecimalKind) ? DecimalKind : "json";
        }
    }

    /// <summary>Formats the SQL type of the sampled category.</summary>
    /// <returns>SQL type declaration.</returns>
    internal string Declaration() => _kind switch
    {
        IntegerKind => "BIGINT",
        DecimalKind => string.Create(CultureInfo.InvariantCulture, $"DECIMAL(28,{_scale})"),
        BooleanKind => "BOOLEAN",
        TextKind => "VARCHAR",
        _ => "JSON",
    };

    /// <summary>Applies the frozen schema to sampled and subsequent records.</summary>
    /// <param name="row">Record.</param>
    /// <returns>Converted column value.</returns>
    /// <exception cref="JsonException">A later value does not fit the sampled category.</exception>
    internal object? Read(IReadOnlyDictionary<string, object?> row)
    {
        if (!row.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var kind = Kind(value);
        if (_kind == "json" || _kind == "null")
        {
            var text = value switch
            {
                JsonElement element => element.GetRawText(),
                string textValue => $"\"{JsonEncodedText.Encode(textValue)}\"",
                bool flag => flag ? "true" : "false",
                long integer => integer.ToString(CultureInfo.InvariantCulture),
                _ => ((decimal)value).ToString(CultureInfo.InvariantCulture)
            };
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }

        if (_kind == DecimalKind && kind == IntegerKind)
        {
            return (decimal)(long)value;
        }

        if (_kind != kind)
        {
            throw new JsonException($"input:$.{name}: expected {_kind}.");
        }

        return value;
    }

    /// <summary>Identifies supported primitive categories without reflection.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Category.</returns>
    private static string Kind(object? value) => value switch
    {
        null => "null",
        long => IntegerKind,
        decimal => DecimalKind,
        bool => BooleanKind,
        string => TextKind,
        _ => "json"
    };
}
