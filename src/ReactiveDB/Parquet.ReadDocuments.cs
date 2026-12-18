// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads flat document annotations.</summary>
public static partial class Parquet
{
    /// <summary>JSON logical union tag.</summary>
    private const int DocumentJsonLogical = 12;

    /// <summary>BSON logical union tag.</summary>
    private const int DocumentBsonLogical = 13;

    /// <summary>JSON converted tag.</summary>
    private const int DocumentJsonConverted = 19;

    /// <summary>BSON converted tag.</summary>
    private const int DocumentBsonConverted = 20;

    /// <summary>Validates and materializes document values.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type identifier.</param>
    /// <param name="values">Decoded nullable values.</param>
    /// <returns>Whether a document annotation was handled.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="FormatException">Annotations or values are invalid.</exception>
    internal static bool ReadDocuments(Dictionary<int, object> field, long physical, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        var converted = field.ContainsKey(ReadValue6) ? ReadNumber(field, ReadValue6) : -1;
        var logical = field.TryGetValue(ReadLogicalTypeField, out var raw) ? ReadStruct(raw) : null;
        var tag = ReadDocumentTag(converted, logical);
        if (tag == 0)
        {
            return false;
        }

        ReadDocumentAnnotation(field, physical, converted, logical, tag);
        ReadDocumentValues(values, tag == DocumentJsonLogical);
        return true;
    }

    /// <summary>Routes documents and existing early primitive conversions.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="values">Decoded values.</param>
    /// <returns>Whether an early conversion handled the field.</returns>
    private static bool ReadDocumentsOrPrimitives(Dictionary<int, object> field, long physical, object?[] values) =>
        ReadDocuments(field, physical, values) || ReadDecimal(field, physical, values) || ReadConvertDate(field, physical, values);

    /// <summary>Identifies a document annotation without accepting conflicts.</summary>
    /// <param name="converted">Legacy annotation.</param>
    /// <param name="logical">Logical union.</param>
    /// <returns>A document tag, or zero for other types.</returns>
    private static int ReadDocumentTag(long converted, Dictionary<int, object>? logical)
    {
        if (converted == DocumentJsonConverted)
        {
            return DocumentJsonLogical;
        }

        if (converted == DocumentBsonConverted)
        {
            return DocumentBsonLogical;
        }

        if (logical is null)
        {
            return 0;
        }

        if (logical.ContainsKey(DocumentJsonLogical))
        {
            return DocumentJsonLogical;
        }

        return logical.ContainsKey(DocumentBsonLogical) ? DocumentBsonLogical : 0;
    }

    /// <summary>Rejects inconsistent document metadata.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="converted">Legacy annotation.</param>
    /// <param name="logical">Logical union.</param>
    /// <param name="tag">Selected document tag.</param>
    /// <exception cref="FormatException">The annotations conflict.</exception>
    private static void ReadDocumentAnnotation(Dictionary<int, object> field, long physical, long converted, Dictionary<int, object>? logical, int tag)
    {
        var expected = tag == DocumentJsonLogical ? DocumentJsonConverted : DocumentBsonConverted;
        if (physical != ReadValue6 || (field.ContainsKey(ReadValue6) && converted != expected))
        {
            throw new FormatException("Conflicting document annotation or physical type.");
        }

        if (logical is not null && (logical.Count != 1 || !logical.TryGetValue(tag, out var payload) || ReadStruct(payload).Count != 0))
        {
            throw new FormatException("Invalid document logical annotation.");
        }
    }

    /// <summary>Copies binary documents and validates JSON text.</summary>
    /// <param name="values">Decoded nullable values.</param>
    /// <param name="json">Whether values contain JSON.</param>
    /// <exception cref="FormatException">A value is invalid.</exception>
    private static void ReadDocumentValues(object?[] values, bool json)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is null)
            {
                continue;
            }

            if (values[index] is not byte[] bytes)
            {
                throw new FormatException("Expected document bytes.");
            }

            values[index] = json ? ReadJsonDocumentText(bytes) : bytes.Clone();
        }
    }

    /// <summary>Validates strict UTF8 and JSON syntax while preserving original text.</summary>
    /// <param name="bytes">Document bytes.</param>
    /// <returns>Validated JSON text.</returns>
    /// <exception cref="FormatException">Text is invalid.</exception>
    private static string ReadJsonDocumentText(byte[] bytes)
    {
        try
        {
            var text = ReadUtf8.GetString(bytes);
            using var document = JsonDocument.Parse(text);
            return text;
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException("Invalid document UTF8.", exception);
        }
        catch (JsonException exception)
        {
            throw new FormatException("Invalid document JSON.", exception);
        }
    }
}
