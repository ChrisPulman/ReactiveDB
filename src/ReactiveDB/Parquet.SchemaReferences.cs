// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates reference and vector schema annotations.</summary>
public static partial class Parquet
{
    /// <summary>File reference logical union tag.</summary>
    private const int SchemaFile = 19;

    /// <summary>Finite vector logical union tag.</summary>
    private const int SchemaFiniteVector = 20;

    /// <summary>Checks group annotations and their immediate storage shape.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="index">Annotated element index.</param>
    /// <exception cref="FormatException">The annotation or storage shape is malformed.</exception>
    private static void ValidateSchemaReferenceAnnotation(List<object> schema, int index)
    {
        var element = ReadStruct(schema[index]);
        if (!element.TryGetValue(ReadLogicalTypeField, out var raw))
        {
            return;
        }

        var union = ReadStruct(raw);
        if (!union.ContainsKey(SchemaFile)
                && !union.ContainsKey(SchemaFiniteVector))
        {
            return;
        }

        var entry = SchemaSingleEntry(union);
        var fields = ReadStruct(entry.Value);
        if (index == 0
                || element.ContainsKey(1)
                || ReadNumber(element, ReadValue3) is < 0 or > 1)
        {
            throw new FormatException("Reference annotations require a required or optional group.");
        }

        if (entry.Key == SchemaFiniteVector)
        {
            ValidateFiniteVector(schema, index, fields, ReadNumber(element, ReadValue5));
            return;
        }

        ValidateFileReference(schema, index, fields, ReadNumber(element, ReadValue5));
    }

    /// <summary>Validates vector shape.</summary>
    /// <param name="schema">Schema.</param>
    /// <param name="index">Index.</param>
    /// <param name="fields">Annotation.</param>
    /// <param name="children">Child count.</param>
    /// <exception cref="FormatException">Invalid vector.</exception>
    private static void ValidateFiniteVector(List<object> schema, int index, Dictionary<int, object> fields, long children)
    {
        if (fields.Count != 1
            || ReadNumber(fields, 1) <= 0
            || children != 1
            || index + ReadValue2 >= schema.Count)
        {
            throw new FormatException("Invalid finite vector metadata.");
        }

        var value = ReadStruct(schema[index + ReadValue2]);
        ValidateVectorShape(ReadStruct(schema[index + 1]), value);
        ValidateVectorElement(value);
    }

    /// <summary>Validates file fields.</summary>
    /// <param name="schema">Schema.</param>
    /// <param name="index">Index.</param>
    /// <param name="fields">Annotation.</param>
    /// <param name="children">Child count.</param>
    /// <exception cref="FormatException">Invalid file.</exception>
    private static void ValidateFileReference(List<object> schema, int index, Dictionary<int, object> fields, long children)
    {
        if (fields.Count != 0)
        {
            throw new FormatException("Invalid file annotation metadata.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var child = 1; child <= children; child++)
        {
            if (index + child >= schema.Count)
            {
                throw new FormatException("Incomplete file reference group.");
            }

            var value = ReadStruct(schema[index + child]);
            ValidateFileReferenceField(value, names);
        }
    }

    /// <summary>Validates canonical vector nodes.</summary>
    /// <param name="list">List group.</param>
    /// <param name="value">Element.</param>
    /// <exception cref="FormatException">Invalid shape.</exception>
    private static void ValidateVectorShape(Dictionary<int, object> list, Dictionary<int, object> value)
    {
        if (ReadText(list, ReadValue4) != "list"
            || list.ContainsKey(1)
            || ReadNumber(list, ReadValue3) != ReadValue2
            || ReadNumber(list, ReadValue5) != 1
            || ReadText(value, ReadValue4) != "element"
            || ReadNumber(value, ReadValue3) != 0
            || value.ContainsKey(ReadValue5))
        {
            throw new FormatException("Invalid finite vector storage shape.");
        }
    }

    /// <summary>Validates vector storage.</summary>
    /// <param name="value">Element.</param>
    /// <exception cref="FormatException">Unsupported storage.</exception>
    private static void ValidateVectorElement(Dictionary<int, object> value)
    {
        var physical = ReadNumber(value, 1);
        var logical = value.TryGetValue(ReadLogicalTypeField, out var annotation) ? SchemaSingleEntry(ReadStruct(annotation)).Key : 0;
        var supported = VectorStorageSupported(physical, logical);
        if (!supported)
        {
            throw new FormatException("Unsupported finite vector element type.");
        }
    }

    /// <summary>Validates an individual file field.</summary>
    /// <param name="value">Field.</param>
    /// <param name="names">Seen names.</param>
    /// <exception cref="FormatException">Invalid field.</exception>
    private static void ValidateFileReferenceField(Dictionary<int, object> value, HashSet<string> names)
    {
        var name = ReadText(value, ReadValue4);
        var physical = FileReferencePhysical(name);
        ValidateFileFieldAnnotation(value, name);
        if (!names.Add(name)
            || physical < 0
            || ReadNumber(value, 1) != physical
            || value.ContainsKey(ReadValue5)
            || ReadNumber(value, ReadValue3) != 1)
        {
            throw new FormatException("Invalid file reference field.");
        }
    }

    /// <summary>Checks field annotations.</summary>
    /// <param name="value">Field metadata.</param>
    /// <param name="name">Field name.</param>
    /// <exception cref="FormatException">Invalid annotation.</exception>
    private static void ValidateFileFieldAnnotation(Dictionary<int, object> value, string name)
    {
        var stringField = name is "uri" or "content_type" or "checksum";
        var logical = value.TryGetValue(ReadLogicalTypeField, out var annotation) ? SchemaSingleEntry(ReadStruct(annotation)).Key : 0;
        var converted = SchemaOptionalNumber(value, ReadValue6);
        if ((stringField
            && logical != 1
            && converted != 0)
            || (!stringField
            && (logical != 0
            || converted is not null)))
        {
            throw new FormatException("Invalid file reference field annotation.");
        }
    }

    /// <summary>Resolves file reference storage.</summary>
    /// <param name="name">Field name.</param>
    /// <returns>The physical type or an invalid sentinel.</returns>
    private static int FileReferencePhysical(string name) => name switch
    {
        "uri" or "content_type" or "checksum" or "inline" => ReadValue6,
        "offset" or "size" => ReadValue2,
        _ => -1
    };

    /// <summary>Checks the permitted vector primitive and annotation combinations.</summary>
    /// <param name="physical">Physical type.</param>
    /// <param name="logical">Logical annotation.</param>
    /// <returns>Whether storage is permitted.</returns>
    private static bool VectorStorageSupported(long physical, int logical)
    {
        if (physical is 0 or ReadValue4 or ReadValue5)
        {
            return logical == 0;
        }

        return physical is 1 or ReadValue2
            ? VectorIntegerLogical(logical)
            : physical == ReadValue7 && VectorFixedLogical(logical);
    }

    /// <summary>Checks integer vector annotations.</summary>
    /// <param name="logical">Logical annotation.</param>
    /// <returns>Whether annotation is permitted.</returns>
    private static bool VectorIntegerLogical(int logical) => logical is 0 or SchemaInteger or ReadValue5;

    /// <summary>Checks fixed byte vector annotations.</summary>
    /// <param name="logical">Logical annotation.</param>
    /// <returns>Whether annotation is permitted.</returns>
    private static bool VectorFixedLogical(int logical) => logical is SchemaHalf or ReadValue5;
}
