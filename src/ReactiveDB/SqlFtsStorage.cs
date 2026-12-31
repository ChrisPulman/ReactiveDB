// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Encodes the full-text definition as a tagged index declaration.</summary>
internal static class SqlFtsStorage
{
    /// <summary>Tag identifying the definition format.</summary>
    private const string Tag = "$fts";

    /// <summary>Stored key property.</summary>
    private const string KeyProperty = "key";

    /// <summary>Stored fields property.</summary>
    private const string FieldsProperty = "fields";

    /// <summary>Stored tokenizer version property.</summary>
    private const string VersionProperty = "version";

    /// <summary>Stored lowercase option.</summary>
    private const string LowerProperty = "lower";

    /// <summary>Stored diacritic option.</summary>
    private const string StripProperty = "strip";

    /// <summary>Stored Porter stemming option.</summary>
    private const string PorterProperty = "porter";

    /// <summary>Stored stopword list.</summary>
    private const string StopwordsProperty = "stopwords";

    /// <summary>Original definition format version.</summary>
    private const int FormatVersion = 1;

    /// <summary>Definition format with stemming and stopwords.</summary>
    private const int AnalyzerFormatVersion = 2;

    /// <summary>Number of properties in an original definition.</summary>
    private const int PropertyCount = 6;

    /// <summary>Number of properties in an analyzer definition.</summary>
    private const int AnalyzerPropertyCount = 8;

    /// <summary>Language-aware storage format.</summary>
    private const int LanguageFormatVersion = 3;

    /// <summary>Language-aware property count.</summary>
    private const int LanguagePropertyCount = 10;

    /// <summary>Language identity property.</summary>
    private const string StemmerProperty = "stemmer";

    /// <summary>Language revision property.</summary>
    private const string StemmerVersionProperty = "stemmerVersion";

    /// <summary>Writes a complete definition.</summary>
    /// <param name="writer">Destination index array.</param>
    /// <param name="definition">Definition to persist.</param>
    internal static void Write(Utf8JsonWriter writer, SqlFtsDefinition definition)
    {
        var extended = definition.Language is not null || definition.Porter || definition.Stopwords is { Length: > 0 };
        writer.WriteStartObject();
        var format = extended ? AnalyzerFormatVersion : FormatVersion;
        writer.WriteNumber(Tag, definition.Language is not null ? LanguageFormatVersion : format);
        writer.WriteString(KeyProperty, definition.Key);
        writer.WriteStartArray(FieldsProperty);
        foreach (var field in definition.Fields)
        {
            writer.WriteStringValue(field);
        }

        writer.WriteEndArray();
        writer.WriteNumber(VersionProperty, definition.Version);
        writer.WriteBoolean(LowerProperty, definition.Lower);
        writer.WriteBoolean(StripProperty, definition.Strip);
        if (extended)
        {
            writer.WriteBoolean(PorterProperty, definition.Porter);
            writer.WriteStartArray(StopwordsProperty);
            if (definition.Stopwords is { } stopwords)
            {
                foreach (var stopword in stopwords)
                {
                    writer.WriteStringValue(stopword);
                }
            }

            writer.WriteEndArray();
        }

        if (definition.Language is { } language)
        {
            writer.WriteString(StemmerProperty, language);
            writer.WriteNumber(StemmerVersionProperty, FullTextScandinavian.CurrentVersion);
        }

        writer.WriteEndObject();
    }

    /// <summary>Reads a strictly validated definition against the table declaration.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="layout">Table declaration.</param>
    /// <returns>Recovered definition.</returns>
    /// <exception cref="InvalidDataException">The definition is malformed or unsupported.</exception>
    internal static SqlFtsDefinition Read(JsonElement item, SqlLayout layout)
    {
        var extended = ValidateProperties(item);
        ValidateOptions(item, extended);
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in layout.Columns)
        {
            _ = columns.Add(column.Name);
        }

        var key = ReadKey(item, columns);
        _ = columns.Add("*");
        var fields = ReadFields(item, columns);
        return new(
            key,
            fields,
            FullTextTokenizer.CurrentVersion,
            item.GetProperty(LowerProperty).GetBoolean(),
            item.GetProperty(StripProperty).GetBoolean(),
            extended && item.GetProperty(PorterProperty).GetBoolean(),
            extended ? ReadStopwords(item) : null,
            ReadLanguage(item));
    }

    /// <summary>Checks the exact set of stored properties.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <returns>Whether the analyzer format is in use.</returns>
    /// <exception cref="InvalidDataException">Properties are missing, repeated or unknown.</exception>
    private static bool ValidateProperties(JsonElement item)
    {
        var format = ReadFormat(item);
        var language = format == LanguageFormatVersion;
        var extended = format >= AnalyzerFormatVersion;
        var properties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in item.EnumerateObject())
        {
            if (!IsStoredProperty(property.Name, extended, language) || !properties.Add(property.Name))
            {
                throw Invalid();
            }
        }

        var count = extended ? AnalyzerPropertyCount : PropertyCount;
        if (properties.Count != (language ? LanguagePropertyCount : count))
        {
            throw Invalid();
        }

        return extended;
    }

    /// <summary>Reads one of the recognized complete definition formats.</summary>
    /// <param name="item">Stored definition.</param>
    /// <returns>The format number.</returns>
    /// <exception cref="InvalidDataException">The format is absent or unsupported.</exception>
    private static int ReadFormat(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(Tag, out var tag)
            || tag.ValueKind != JsonValueKind.Number || !tag.TryGetInt32(out var format)
            || format is not (FormatVersion or AnalyzerFormatVersion or LanguageFormatVersion))
        {
            throw Invalid();
        }

        return format;
    }

    /// <summary>Recognizes properties allowed by the selected storage format.</summary>
    /// <param name="name">Stored property name.</param>
    /// <param name="extended">Whether analyzer settings are present.</param>
    /// <param name="language">Whether language settings are present.</param>
    /// <returns>Whether the property is allowed.</returns>
    private static bool IsStoredProperty(string name, bool extended, bool language) => name switch
    {
        StemmerProperty or StemmerVersionProperty => language,
        PorterProperty or StopwordsProperty => extended,
        _ => name is Tag or KeyProperty or FieldsProperty or VersionProperty or LowerProperty or StripProperty,
    };

    /// <summary>Checks stored versions and option kinds.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="extended">Whether analyzer settings are present.</param>
    /// <exception cref="InvalidDataException">A version or option is invalid.</exception>
    private static void ValidateOptions(JsonElement item, bool extended)
    {
        if (!NumberEquals(item.GetProperty(VersionProperty), FullTextTokenizer.CurrentVersion)
            || item.GetProperty(LowerProperty).ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || item.GetProperty(StripProperty).ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || (extended && item.GetProperty(PorterProperty).ValueKind is not (JsonValueKind.True or JsonValueKind.False)))
        {
            throw Invalid();
        }
    }

    /// <summary>Validates the pinned language identity and algorithm revision.</summary>
    /// <param name="item">Stored definition.</param>
    /// <returns>The selected language, or null for a legacy analyzer.</returns>
    /// <exception cref="InvalidDataException">The language or revision is malformed.</exception>
    private static string? ReadLanguage(JsonElement item)
    {
        if (!NumberEquals(item.GetProperty(Tag), LanguageFormatVersion))
        {
            return null;
        }

        var value = item.GetProperty(StemmerProperty);
        var revision = item.GetProperty(StemmerVersionProperty);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not ("swedish" or "norwegian")
            || !PositiveRevision(revision) || item.GetProperty(PorterProperty).GetBoolean())
        {
            throw Invalid();
        }

        return value.GetString();
    }

    /// <summary>Accepts versioned definitions because recovery rebuilds all postings from base text.</summary>
    /// <param name="revision">Persisted algorithm revision.</param>
    /// <returns>Whether the revision is a positive integer.</returns>
    private static bool PositiveRevision(JsonElement revision) => revision.ValueKind == JsonValueKind.Number && revision.TryGetInt32(out var value) && value > 0;

    /// <summary>Reads individually validated stopword tokens.</summary>
    /// <param name="item">Tagged analyzer definition.</param>
    /// <returns>Stored stopword list.</returns>
    /// <exception cref="InvalidDataException">The list or a word is invalid.</exception>
    private static string[] ReadStopwords(JsonElement item)
    {
        var stored = item.GetProperty(StopwordsProperty);
        if (stored.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var words = new List<string>();
        foreach (var value in stored.EnumerateArray())
        {
            var word = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (string.IsNullOrEmpty(word) || !FullTextStopwords.IsWord(word))
            {
                throw Invalid();
            }

            words.Add(word);
        }

        return words.ToArray();
    }

    /// <summary>Reads a key that names a declared column.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="columns">Declared column names.</param>
    /// <returns>Validated key name.</returns>
    /// <exception cref="InvalidDataException">The key is invalid.</exception>
    private static string ReadKey(JsonElement item, HashSet<string> columns)
    {
        var value = item.GetProperty(KeyProperty);
        var key = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (string.IsNullOrWhiteSpace(key) || !columns.Contains(key))
        {
            throw Invalid();
        }

        return key;
    }

    /// <summary>Reads a nonempty set of distinct declared fields.</summary>
    /// <param name="item">Tagged definition.</param>
    /// <param name="columns">Declared column names.</param>
    /// <returns>Validated field names.</returns>
    /// <exception cref="InvalidDataException">The fields are invalid.</exception>
    private static string[] ReadFields(JsonElement item, HashSet<string> columns)
    {
        var storedFields = item.GetProperty(FieldsProperty);
        if (storedFields.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var fields = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in storedFields.EnumerateArray())
        {
            var field = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (string.IsNullOrWhiteSpace(field) || !columns.Contains(field) || !seen.Add(field))
            {
                throw Invalid();
            }

            fields.Add(field);
        }

        if (fields.Count == 0)
        {
            throw Invalid();
        }

        return fields.ToArray();
    }

    /// <summary>Tests a JSON integer against its supported version.</summary>
    /// <param name="value">Encoded number.</param>
    /// <param name="expected">Supported version.</param>
    /// <returns>Whether the number matches.</returns>
    private static bool NumberEquals(JsonElement value, int expected) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number == expected;

    /// <summary>Creates the stored definition error.</summary>
    /// <returns>The validation error.</returns>
    private static InvalidDataException Invalid() => new("Invalid stored full-text definition.");
}
