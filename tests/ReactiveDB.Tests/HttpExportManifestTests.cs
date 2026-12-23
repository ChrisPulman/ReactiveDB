// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks malformed published-object manifests stop before the data request.</summary>
public sealed class HttpExportManifestTests
{
    /// <summary>Maximum permitted data length.</summary>
    private const long MaximumBytes = 100;

    /// <summary>Manifest size prefix offset.</summary>
    private const int LengthOffset = 8;

    /// <summary>Path hash offset.</summary>
    private const int HashOffset = 16;

    /// <summary>Offset of the manifest's entity tag.</summary>
    private const int TagOffset = 48;

    /// <summary>First byte count greater than the manifest limit.</summary>
    private const int ExcessManifestLength = 561;

    /// <summary>Rejects truncated fixed fields or a missing or incomplete entity tag.</summary>
    /// <param name="length">Truncated manifest length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(7)]
    [Arguments(15)]
    [Arguments(47)]
    [Arguments(TagOffset)]
    [Arguments(49)]
    public async Task TruncatedManifestIsRejected(int length)
    {
        var bytes = ValidManifest();
        Array.Resize(ref bytes, length);
        await AssertRejectedAsync(bytes);
    }

    /// <summary>Rejects a manifest larger than the permitted bounded response.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedManifestIsRejected()
    {
        var bytes = ValidManifest();
        Array.Resize(ref bytes, ExcessManifestLength);
        await AssertRejectedAsync(bytes);
    }

    /// <summary>Rejects malformed magic, length, and path hash fields.</summary>
    /// <param name="field">Field to corrupt.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("magic")]
    [Arguments("negative")]
    [Arguments("over-limit")]
    [Arguments("hash")]
    public async Task InvalidFieldsAreRejected(string field)
    {
        var bytes = ValidManifest();
        switch (field)
        {
            case "magic":
            {
                bytes[0] ^= 1;
                break;
            }

            case "negative":
            {
                BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(LengthOffset), -1);
                break;
            }

            case "over-limit":
            {
                BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(LengthOffset), MaximumBytes + 1);
                break;
            }

            default:
            {
                bytes[HashOffset] ^= 1;
                break;
            }
        }

        await AssertRejectedAsync(bytes);
    }

    /// <summary>Rejects non-strong, malformed or non-ASCII manifest entity tags.</summary>
    /// <param name="tag">Literal tag bytes encoded as UTF-8.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("*")]
    [Arguments("W/\"v1\"")]
    [Arguments("v1")]
    [Arguments("\"v1")]
    [Arguments("\"a\"b\"")]
    [Arguments("\"a\nb\"")]
    [Arguments("\"é\"")]
    public async Task InvalidTagIsRejected(string tag)
    {
        var bytes = ValidManifest();
        var tagBytes = Encoding.UTF8.GetBytes(tag);
        Array.Resize(ref bytes, TagOffset + tagBytes.Length);
        tagBytes.CopyTo(bytes, TagOffset);
        await AssertRejectedAsync(bytes);
    }

    /// <summary>Creates a valid manifest for the test data address.</summary>
    /// <returns>Encoded manifest bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] ValidManifest() =>
        HttpObject.CreateManifest(HttpExportHandler.Data, 1, EntityTagHeaderValue.Parse("\"v1\""));

    /// <summary>Verifies rejection after the manifest request and before any data request.</summary>
    /// <param name="bytes">Malformed manifest response bytes.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(byte[] bytes)
    {
        var requests = 0;
        using var handler = new HttpExportHandler((_, _) =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        });
        using var client = HttpFixture.Client(handler);
        await Assert.That(() => HttpObject.OpenPublishedAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            MaximumBytes,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(1);
    }
}
