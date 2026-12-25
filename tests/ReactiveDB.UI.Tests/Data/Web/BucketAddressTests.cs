// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Web;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Checks how addresses of buckets are read.</summary>
public sealed class BucketAddressTests
{
    /// <summary>Region that a server names.</summary>
    private const string Region = "eu-west-1";

    /// <summary>The bucket and the folder are separated for every way to write them.</summary>
    /// <param name="text">Typed address.</param>
    /// <param name="folder">Typed folder.</param>
    /// <param name="bucket">Address of the bucket.</param>
    /// <param name="prefix">Start of the keys.</param>
    /// <param name="name">Short name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s3://my-bucket", "", "https://my-bucket.s3.amazonaws.com/", "", "my-bucket")]
    [Arguments("s3://my-bucket/sales/2026", "q1/", "https://my-bucket.s3.amazonaws.com/", "sales/2026/q1/", "q1")]
    [Arguments("s3://my.bucket/a", "", "https://s3.amazonaws.com/my.bucket", "a/", "a")]
    [Arguments("https://my-bucket.s3.eu-central-1.amazonaws.com/sales%20x/", "", "https://my-bucket.s3.eu-central-1.amazonaws.com/", "sales x/", "sales x")]
    [Arguments("https://s3.eu-central-1.amazonaws.com/my-bucket/sales/", "/q1/", "https://s3.eu-central-1.amazonaws.com/my-bucket", "sales/q1/", "q1")]
    [Arguments("https://s3.eu-central-1.amazonaws.com/my-bucket", "", "https://s3.eu-central-1.amazonaws.com/my-bucket", "", "my-bucket")]
    [Arguments("http://localhost:9000/team/my-bucket", "sales", "http://localhost:9000/team/my-bucket", "sales/", "sales")]
    public async Task BucketAndFolderAreSeparated(string text, string folder, string bucket, string prefix, string name)
    {
        var place = BucketAddress.Parse(text, folder);
        await Assert.That(place.Bucket.AbsoluteUri).IsEqualTo(bucket);
        await Assert.That(place.Prefix).IsEqualTo(prefix);
        await Assert.That(place.Name).IsEqualTo(name);
    }

    /// <summary>Addresses that belong to one file are refused.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherAddressesAreRefused()
    {
        await Assert.That(BucketAddress.Problem("https://b.s3.amazonaws.com/a.csv?X-Amz-Signature=secret")).Contains("Open from the web");
        await Assert.That(BucketAddress.Problem("https://b.s3.amazonaws.com/a.csv?X-Amz-Signature=secret")).DoesNotContain("secret");
        await Assert.That(BucketAddress.Problem("s3://")).Contains("name of the bucket");
        await Assert.That(BucketAddress.Problem("https://ann:pw@example.com/b")).Contains("Remove the user name");
    }

    /// <summary>The address for another region keeps the bucket.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegionsAreReplaced()
    {
        await Assert.That(BucketAddress.InRegion(new("https://b.s3.amazonaws.com/"), Region)!.AbsoluteUri).IsEqualTo("https://b.s3.eu-west-1.amazonaws.com/");
        await Assert.That(BucketAddress.InRegion(new("https://s3.us-east-1.amazonaws.com/b"), Region)!.AbsoluteUri).IsEqualTo("https://s3.eu-west-1.amazonaws.com/b");
        await Assert.That(BucketAddress.InRegion(new("https://storage.example.com/b"), Region)).IsNull();
        await Assert.That(BucketAddress.InRegion(new("https://b.s3.amazonaws.com/"), "evil.example/")).IsNull();
    }
}
