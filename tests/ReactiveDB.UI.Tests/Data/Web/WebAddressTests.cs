// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Checks which addresses are accepted, and how they are shown.</summary>
public sealed class WebAddressTests
{
    /// <summary>Addresses are completed, and everything that a server needs is kept.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="expected">Address.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" example.com/a.csv ", "https://example.com/a.csv")]
    [Arguments("https://example.com/a%20b.csv?X-Sig=1%2F2#top", "https://example.com/a%20b.csv?X-Sig=1%2F2")]
    [Arguments("http://localhost:8080/a.csv", "http://localhost:8080/a.csv")]
    [Arguments("http://127.0.0.1/a.csv", "http://127.0.0.1/a.csv")]
    [Arguments("https://例え.jp/データ.csv", "https://例え.jp/%E3%83%87%E3%83%BC%E3%82%BF.csv")]
    public async Task UsableAddressesAreCompleted(string text, string expected) => await Assert.That(WebAddress.Parse(text).AbsoluteUri).IsEqualTo(expected);

    /// <summary>Other addresses are refused with the reason, and a password never appears in it.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="reason">Part of the message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "Enter an address")]
    [Arguments("http://example.com/a.csv", "only works for a server on this computer")]
    [Arguments("https://ann:hunter2@example.com/a.csv", "Remove the user name and password")]
    [Arguments("ann:hunter2@example.com/a.csv", "Remove the user name and password")]
    [Arguments("http://ann:hunter2@localhost/a.csv", "Remove the user name and password")]
    [Arguments("s3://bucket/a.csv", "Open from S3 storage")]
    [Arguments("ftp://example.com/a.csv", "https")]
    [Arguments("/home/ann/a.csv", "path on this computer")]
    [Arguments("file:///home/ann/a.csv", "path on this computer")]
    [Arguments("https://", "not a complete web address")]
    [Arguments("two words", "not a complete web address")]
    public async Task OtherAddressesAreRefused(string text, string reason)
    {
        var problem = WebAddress.Problem(text);
        await Assert.That(problem).Contains(reason);
        await Assert.That(problem).DoesNotContain("hunter2");
        await Assert.That(() => WebAddress.Parse(text)).Throws<InputException>();
    }

    /// <summary>A signature is never part of a text or a file name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TheQueryIsNeverShown()
    {
        const string text = "https://example.com:444/a/caf%C3%A9%20x.csv?X-Amz-Signature=secret&file=other.csv";
        await Assert.That(WebAddress.Show(WebAddress.Parse(text))).IsEqualTo("https://example.com:444/a/café x.csv");
        await Assert.That(WebAddress.FileName(text)).IsEqualTo("café x.csv");
        await Assert.That(new WebSource(WebAddress.Parse(text), null, 1).ToString()).DoesNotContain("secret");
        await Assert.That(WebAddress.HasQuery(WebAddress.Parse(text))).IsTrue();
        await Assert.That(WebAddress.FileName("https://example.com/")).IsEqualTo(string.Empty);
    }

    /// <summary>A name from an address cannot lead to another folder.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileNamesStayInTheirFolder()
    {
        await Assert.That(WebAddress.FileName("https://example.com/a/..%2F..%2Fetc%2Fpasswd.csv")).IsEqualTo("_.._.._etc_passwd.csv");
        await Assert.That(WebAddress.FileName("https://example.com/a/%2E%2Ehidden.csv")).IsEqualTo("_..hidden.csv");
    }

    /// <summary>Every character of a key keeps its meaning in the address.</summary>
    /// <param name="key">Key.</param>
    /// <param name="path">Escaped path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a b/c+d.csv", "/bucket/a%20b/c%2Bd.csv")]
    [Arguments("../x/./y", "/bucket/%2E%2E/x/%2E/y")]
    [Arguments("a//b?c#d%20", "/bucket/a//b%3Fc%23d%2520")]
    [Arguments("Übersicht.csv", "/bucket/%C3%9Cbersicht.csv")]
    public async Task KeysAreEscaped(string key, string path)
    {
        var address = WebAddress.OfObject(new("https://example.com/bucket/"), key);
        await Assert.That(address.OriginalString).IsEqualTo($"https://example.com{path}");
        await Assert.That(address.AbsoluteUri).IsEqualTo($"https://example.com{path}");
    }
}
