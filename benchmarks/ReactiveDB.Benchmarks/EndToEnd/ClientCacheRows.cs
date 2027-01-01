// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Persistence contracts shared by the Native AOT cache scenarios.</summary>
internal static partial class ClientCacheRows
{
    /// <summary>Whole-root definition.</summary>
    internal static readonly TableDefinition<string, Bundle> Roots = new("drive_cache", static row => row.Root);

    /// <summary>Whole-root definition with the same generated codec as the page rows.</summary>
    internal static readonly TableDefinition<string, Bundle> Bundles = new("bundles", static row => row.Root);

    /// <summary>Per-page definition.</summary>
    internal static readonly TableDefinition<(string Root, int Number), Page> Pages = new("pages", static row => (row.Root, row.Number));

    /// <summary>Generation definition.</summary>
    internal static readonly TableDefinition<string, Header> Headers = new("headers", static row => row.Root);

    /// <summary>Registered codecs.</summary>
    internal static readonly DatabaseSchema Schema = new DatabaseSchema()
        .Register(Roots, JsonMetadataServices.CreateValueInfo<Bundle[]>(new() { TypeInfoResolver = JsonTypeInfoResolver.Combine() }, new BundleCodec()))
        .Register(Bundles, CacheJson.Default.BundleArray)
        .Register(Pages, CacheJson.Default.PageArray)
        .Register(Headers, CacheJson.Default.HeaderArray);

    /// <summary>Generated metadata for the page layout.</summary>
    [JsonSerializable(typeof(Bundle[]))]
    [JsonSerializable(typeof(Page[]))]
    [JsonSerializable(typeof(Header[]))]
    internal sealed partial class CacheJson : JsonSerializerContext;

    /// <summary>Compact array contract for the whole-root layout.</summary>
    private sealed class BundleCodec : JsonConverter<Bundle[]>
    {
        /// <inheritdoc/>
        public override Bundle[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var rows = new List<Bundle>();
            while (reader.Read() && reader.TokenType == JsonTokenType.StartArray)
            {
                _ = reader.Read();
                var root = reader.GetString()!;
                _ = reader.Read();
                var version = reader.GetInt32();
                _ = reader.Read();
                var pages = new List<byte[]>();
                while (reader.Read() && reader.TokenType == JsonTokenType.String)
                {
                    pages.Add(reader.GetBytesFromBase64());
                }

                _ = reader.Read();
                rows.Add(new(root, version, pages.ToArray()));
            }

            return rows.ToArray();
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, Bundle[] value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var row in value)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(row.Root);
                writer.WriteNumberValue(row.Version);
                writer.WriteStartArray();
                foreach (var page in row.Pages)
                {
                    writer.WriteBase64StringValue(page);
                }

                writer.WriteEndArray();
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
        }
    }

    /// <summary>Published page count for one root.</summary>
    /// <param name="Root">Root identifier.</param>
    /// <param name="Generation">Publication number.</param>
    /// <param name="Count">Number of pages.</param>
    internal sealed record Header(string Root, int Generation, int Count);

    /// <summary>Owned bytes for one page.</summary>
    /// <param name="Root">Root identifier.</param>
    /// <param name="Number">Zero-based ordinal.</param>
    /// <param name="Bytes">Packed payload.</param>
    internal sealed record Page(string Root, int Number, byte[] Bytes);

    /// <summary>All pages in a single row.</summary>
    /// <param name="Root">Root identifier.</param>
    /// <param name="Version">Cache format version.</param>
    /// <param name="Pages">Ordered payloads.</param>
    internal sealed record Bundle(string Root, int Version, byte[][] Pages);
}
