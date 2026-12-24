// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks structural validation of S3 listing XML.</summary>
public sealed class HttpListingXmlTests
{
    /// <summary>Maximum number of listing entries on one page.</summary>
    private const int MaximumEntries = 1000;

    /// <summary>Rejects invalid roots, namespaces, DTDs and malformed XML.</summary>
    /// <param name="xml">Invalid listing document.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<Other><IsTruncated>false</IsTruncated></Other>")]
    [Arguments("<ListBucketResult xmlns='https://wrong.invalid/'><IsTruncated>false</IsTruncated></ListBucketResult>")]
    [Arguments("<!DOCTYPE ListBucketResult [<!ENTITY x 'false'>]><ListBucketResult><IsTruncated>&x;</IsTruncated></ListBucketResult>")]
    [Arguments("<ListBucketResult><IsTruncated>false</IsTruncated>")]
    [Arguments("<ListBucketResult xmlns='http://s3.amazonaws.com/doc/2006-03-01/'><IsTruncated xmlns=''>false</IsTruncated></ListBucketResult>")]
    [Arguments("<ListBucketResult xmlns=''><IsTruncated>false</IsTruncated><Contents><Key xmlns='urn:x'>one</Key><Size>1</Size><ETag>&quot;v1&quot;</ETag></Contents></ListBucketResult>")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InvalidDocumentIsRejected(string xml) => AssertRejectedAsync(xml);

    /// <summary>Rejects common prefixes and invalid or duplicated encoding declarations.</summary>
    /// <param name="element">Extra document element.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<CommonPrefixes><Prefix>folder/</Prefix></CommonPrefixes>")]
    [Arguments("<EncodingType>base64</EncodingType>")]
    [Arguments("<EncodingType>url</EncodingType><EncodingType>url</EncodingType>")]
    [Arguments("<EncodingType />")]
    [Arguments("<Contents />")]
    [Arguments("<Contents></Contents>")]
    [Arguments("<Contents> \n <Key>lost</Key><Size>1</Size>")]
    [Arguments("<KeyCount>0</KeyCount><KeyCount>0</KeyCount>")]
    public async Task InvalidMetadataIsRejected(string element)
    {
        var xml = $"<ListBucketResult><IsTruncated>false</IsTruncated>{element}</ListBucketResult>";
        await AssertRejectedAsync(xml);
    }

    /// <summary>Rejects a key count inconsistent with the number of entries.</summary>
    /// <param name="declared">Incorrect declared count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(2)]
    public async Task KeyCountMismatchIsRejected(int declared)
    {
        var entry = HttpListingFixture.Entry("one");
        var xml = $"<ListBucketResult><IsTruncated>false</IsTruncated><KeyCount>{declared}</KeyCount>{entry}</ListBucketResult>";
        await AssertRejectedAsync(xml);
    }

    /// <summary>Rejects a listing page with more than one thousand entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessEntriesAreRejected()
    {
        var xml = new StringBuilder("<ListBucketResult><IsTruncated>false</IsTruncated>");
        for (var index = 0; index <= MaximumEntries; index++)
        {
            _ = xml.Append(HttpListingFixture.Entry($"key{index}"));
        }

        _ = xml.Append("</ListBucketResult>");
        await AssertRejectedAsync(xml.ToString());
    }

    /// <summary>Checks a malformed page raises an error after one request.</summary>
    /// <param name="xml">Document returned by the fake server.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(string xml)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full(Encoding.UTF8.GetBytes(xml));
        });
        await Assert.That(async () => await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            "*",
            1,
            CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(1);
    }
}
