// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Xml;

namespace ReactiveDB;

/// <summary>Parses bounded object listing XML without external resolution.</summary>
public sealed partial class HttpObject
{
    /// <summary>Encoding metadata name.</summary>
    private const string EncodingField = "EncodingType";

    /// <summary>Maximum number of keys in a ListObjectsV2 response.</summary>
    private const int MaximumEntries = 1000;

    /// <summary>Validates the complete response before exposing any matching entry.</summary>
    /// <param name="client">Transport retained for pinned reads.</param>
    /// <param name="bytes">Bounded response.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>Validated entries and continuation.</returns>
    /// <exception cref="InvalidDataException">Invalid listing envelope.</exception>
    private static ListingPage ParseListing(HttpClient client, byte[] bytes, CancellationToken token)
    {
        using var input = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = PageBytes });
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "ListBucketResult"
            || reader.NamespaceURI is not ("" or "http://s3.amazonaws.com/doc/2006-03-01/"))
        {
            throw new InvalidDataException(Failure);
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new List<(string Key, long Length, string Tag)>();
        var ns = reader.NamespaceURI;
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1)
            {
                continue;
            }

            ReadListingField(reader, ns, fields, rows);
        }

        var next = Continuation(fields, rows.Count);
        var encoded = fields.GetValueOrDefault(EncodingField) == "url";
        var entries = new List<HttpObjectEntry>(rows.Count);
        foreach (var row in rows)
        {
            entries.Add(new(client, DecodeKey(row.Key, encoded), row.Length, row.Tag));
        }

        return new(entries, next);
    }

    /// <summary>Consumes a single direct child of the listing envelope.</summary>
    /// <param name="reader">Reader at the child.</param>
    /// <param name="ns">Expected namespace.</param>
    /// <param name="fields">Unique response fields.</param>
    /// <param name="rows">Pending objects, decoded after reading EncodingType.</param>
    /// <exception cref="InvalidDataException">Invalid listing structure.</exception>
    private static void ReadListingField(XmlReader reader, string ns, Dictionary<string, string> fields, List<(string Key, long Length, string Tag)> rows)
    {
        if (reader.NamespaceURI != ns || reader.LocalName == "CommonPrefixes")
        {
            throw new InvalidDataException(Failure);
        }

        if (reader.LocalName == "Contents")
        {
            if (rows.Count == MaximumEntries || reader.IsEmptyElement)
            {
                throw new InvalidDataException(Failure);
            }

            rows.Add(ReadListingObject(reader, ns));
        }
        else if (reader.LocalName is "KeyCount" or "IsTruncated" or "NextContinuationToken" or EncodingField)
        {
            using var child = reader.ReadSubtree();
            _ = child.Read();
            fields.Add(child.LocalName, child.ReadElementContentAsString());
        }
    }

    /// <summary>Reads a single object, rejecting duplicate, missing and malformed fields.</summary>
    /// <param name="reader">Reader positioned at a nonempty Contents element.</param>
    /// <param name="ns">Expected namespace.</param>
    /// <returns>Raw key, byte count and validator.</returns>
    /// <exception cref="InvalidDataException">Invalid object metadata.</exception>
    private static (string Key, long Length, string Tag) ReadListingObject(XmlReader reader, string ns)
    {
        string? key = null;
        string? tag = null;
        string? size = null;
        var objectDepth = reader.Depth;
        _ = reader.Read();
        while (reader.Depth > objectDepth)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
                continue;
            }

            if (reader.NamespaceURI != ns)
            {
                throw new InvalidDataException(Failure);
            }

            switch (reader.LocalName)
            {
                case "Key":
                {
                    key = ReadUnique(reader, key);
                    break;
                }

                case "ETag":
                {
                    tag = ReadUnique(reader, tag);
                    break;
                }

                case "Size":
                {
                    size = ReadUnique(reader, size);
                    break;
                }

                default:
                {
                    reader.Skip();
                    break;
                }
            }
        }

        return ValidateListingObject(key, size, tag);
    }

    /// <summary>Validates the scalar fields of an object.</summary>
    /// <param name="key">Raw key.</param>
    /// <param name="size">Decimal length.</param>
    /// <param name="tag">Strong validator.</param>
    /// <returns>Checked fields.</returns>
    /// <exception cref="InvalidDataException">Invalid scalar.</exception>
    private static (string Key, long Length, string Tag) ValidateListingObject(string? key, string? size, string? tag)
    {
        if (key is null || tag is null || tag.Length > MaximumTagBytes || !IsStrongTag(tag)
            || !long.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            throw new InvalidDataException(Failure);
        }

        return (key, length, tag);
    }

    /// <summary>Reads one plain-text field exactly once.</summary>
    /// <param name="reader">Field reader.</param>
    /// <param name="existing">Previously observed value.</param>
    /// <returns>Scalar XML text.</returns>
    /// <exception cref="InvalidDataException">Duplicate field.</exception>
    private static string ReadUnique(XmlReader reader, string? existing) =>
        existing is null ? reader.ReadElementContentAsString() : throw new InvalidDataException(Failure);

    /// <summary>Checks response metadata and determines whether another request is required.</summary>
    /// <param name="fields">Unique page fields.</param>
    /// <param name="count">Observed object count.</param>
    /// <returns>The opaque next token or null for the last page.</returns>
    /// <exception cref="InvalidDataException">Inconsistent response metadata.</exception>
    private static string? Continuation(Dictionary<string, string> fields, int count)
    {
        const int maximumTokenLength = 4096;
        if (fields.GetValueOrDefault(EncodingField) is not (null or "url")
            || (fields.TryGetValue("KeyCount", out var text) && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var expected) || expected != count)))
        {
            throw new InvalidDataException(Failure);
        }

        var next = fields.GetValueOrDefault("NextContinuationToken");
        return fields.GetValueOrDefault("IsTruncated") switch
        {
            "true" when next is { Length: > 0 and <= maximumTokenLength } => next,
            "false" when next is null => null,
            _ => throw new InvalidDataException(Failure),
        };
    }

    /// <summary>One validated listing response.</summary>
    /// <param name="Entries">Objects in server order.</param>
    /// <param name="Next">Opaque next page token.</param>
    private readonly record struct ListingPage(List<HttpObjectEntry> Entries, string? Next);
}
