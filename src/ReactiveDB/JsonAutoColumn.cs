// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Freezes a sampled column conversion without lossy numeric coercion.</summary>
/// <param name="name">Column identity.</param>
/// <param name="mapThreshold">Distinct nested fields above which objects infer as maps.</param>
/// <param name="appearanceThreshold">Average nested field appearance below which objects infer as maps.</param>
internal sealed class JsonAutoColumn(string name, int mapThreshold = int.MaxValue, double appearanceThreshold = 0)
{
    /// <summary>Decimal category.</summary>
    private const string DecimalKind = "decimal";

    /// <summary>Integer category.</summary>
    private const string IntegerKind = "integer";

    /// <summary>Boolean category.</summary>
    private const string BooleanKind = "boolean";

    /// <summary>Text category.</summary>
    private const string TextKind = "string";

    /// <summary>Distinct nested object fields when structural inference is enabled.</summary>
    private readonly HashSet<string> _fields = [];

    /// <summary>Sampled primitive category, or JSON for incompatible values.</summary>
    private string _kind = "null";

    /// <summary>Maximum decimal scale of the sampled values.</summary>
    private int _scale;

    /// <summary>Number of non-null objects sampled.</summary>
    private long _objects;

    /// <summary>Sum of distinct field appearances in sampled objects.</summary>
    private long _appearances;

    /// <summary>Whether all observed non-null values are objects.</summary>
    private bool _objectsOnly = true;

    /// <summary>Gets whether the sampled objects meet either configured map inference rule.</summary>
    private bool IsMap => _objectsOnly && _objects > 0 && (_fields.Count > mapThreshold || (_fields.Count > 0 && (double)_appearances / _objects / _fields.Count < appearanceThreshold));

    /// <summary>Merges a sampled value into the column category.</summary>
    /// <param name="value">Sample value.</param>
    internal void Observe(object? value)
    {
        var kind = Kind(value);
        if (kind == "null")
        {
            return;
        }

        ObserveStructure(value);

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
    internal string Declaration() => IsMap ? "MAP(VARCHAR, JSON)" : _kind switch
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
        if (IsMap)
        {
            return ReadMap(value);
        }

        if (_kind == "json" || _kind == "null")
        {
            return value is JsonElement nested ? nested.Clone() : AsJson(value);
        }

        if (_kind == DecimalKind && kind == IntegerKind)
        {
            return (decimal)(long)value;
        }

        if (_kind != kind)
        {
            var exception = new JsonException($"input:$.{name}: expected {_kind}.");
            new FileDiagnostic("JSON_CONVERSION", string.Empty, 0, null, $"$.{name}").Attach(exception);
            throw exception;
        }

        return value;
    }

    /// <summary>Preserves primitive values as exact JSON.</summary>
    /// <param name="value">Non-null primitive.</param>
    /// <returns>Independent JSON value.</returns>
    private static JsonElement AsJson(object value)
    {
        var text = value switch
        {
            string textValue => $"\"{JsonEncodedText.Encode(textValue)}\"",
            bool flag => flag ? "true" : "false",
            long integer => integer.ToString(CultureInfo.InvariantCulture),
            _ => ((decimal)value).ToString(CultureInfo.InvariantCulture)
        };
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Materializes an ordered map with exact JSON child values and last-key-wins semantics.</summary>
    /// <param name="value">Value under the frozen map schema.</param>
    /// <returns>A SQL map.</returns>
    /// <exception cref="JsonException">A later value is not an object.</exception>
    private static SqlMap ReadMap(object value)
    {
        if (value is not JsonElement { ValueKind: JsonValueKind.Object } element)
        {
            throw new JsonException("Expected an object under the inferred map schema.");
        }

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            fields[property.Name] = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.Clone();
        }

        return SqlMap.FromConverted([.. fields.Keys], [.. fields.Values]);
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

    /// <summary>Counts nested object field appearances without counting duplicate keys twice.</summary>
    /// <param name="value">Sampled value.</param>
    private void ObserveStructure(object? value)
    {
        if (mapThreshold == int.MaxValue && appearanceThreshold == 0)
        {
            return;
        }

        if (value is not JsonElement { ValueKind: JsonValueKind.Object } element)
        {
            _objectsOnly = false;
            return;
        }

        _objects++;
        var seen = new HashSet<string>();
        foreach (var property in element.EnumerateObject())
        {
            _ = _fields.Add(property.Name);
            _ = seen.Add(property.Name);
        }

        _appearances += seen.Count;
    }
}
