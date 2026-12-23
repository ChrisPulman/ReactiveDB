// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks calendar metadata and independent Apache ORC interoperability.</summary>
public sealed class OrcApacheInteropTests
{
    /// <summary>Apache ORC Java 2.3.1, proleptic Gregorian, zlib, one stripe with indexes and three rows.</summary>
    private const string ApacheFile =
        "T1JDEQAACgYSBAgDUAAsAADjEudiZ4AAIR4OJiE2Dl4BBgneAEYAOgAA41Lg4mSAASFhDiYlXi4GIfaC0twC3XMbJfgCGAEmAADjEuXiYIACIU4O"
        + "Ji1mLkbGAEYAMgAA45LiYmeAACF+DqYAxiROjgYOgQYOiQYOACwAAOMS52JngAAhHg4mITYOJgE2CY4ARgAsAADjEudiZ4AAIR4OJis2jvm/RAQY"
        + "AhgBBQAA/8AHAABGAdAFAAD/wA8AAHB1bXAtzrEHAABGAXAFAAD/wAUAAP+ABQAA/8AHAABCAcAFAAD/oAcAAEYBJgUAAP/AEQAAbgEFPR8AAACm"
        + "AABNzLEOwCAIBFBEIUaXpkNDE4f+/1eWnjd0IM/jDMO7HxJzfJa4ocYDa1ywxYLG3qHkf0tL6sjKrDFSTfe+cr+VvGfoG3tjb8zO7DFP7ZKjnP9b"
        + "X8YAAOPK5WLhYA5g4OLjYBJi4+AVYJDgDWCM4OYS5WBS4uViEGIvKM0t0D23UYIPKCzKxc3BpMXMxcgI5HBxCXIwgdQmcXI0cAg0cEg0cECNYRJg"
        + "k+AAGwPkW7FxzP8lIsAA5AsAAI4BAONgFrjIJMXNwSywglEiQCFMg1lJl4NHiJWRiZmFTYqtODWvOL9IiqU4syRVii0xuSSzLFWKvTgxtyAntViK"
        + "OSWxUomJgwWI2YGYQYmVg0uIkRXIZAZifgNmKxYO5gAGKz4OJiE2Dl4BBgneAMYIbitRDiYlXi4GIfaC0twC3XMbJfiAwqJW3BxMWsxcjIxADpeV"
        + "IAcTSG0SJ0cDh0ADh0QDB9QYJgE2CQ6wMUC+FRvH/F8iAgxAvoDDBD8PhgimJFYjPWM9QwAIygEQARiAgBAiAgAMKGYwCYL0AwNPUkMY";

    /// <summary>Checks typed values, nested nulls and a date before the Gregorian reform.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsApacheFile()
    {
        const int year = 1500;
        const long sensor = -7;
        const int last = 2;
        const int count = 3;
        await using var stream = new MemoryStream(Convert.FromBase64String(ApacheFile));
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["sensor"]).IsEqualTo((object)sensor);
        await Assert.That(rows[0]["site"]).IsEqualTo((object)"pump-α");
        await Assert.That((bool)rows[0]["active"]!).IsTrue();
        await Assert.That(rows[0]["day"]).IsEqualTo((object)new DateOnly(year, 1, 1));
        var values = (object?[])rows[0]["samples"]!;
        await Assert.That(values.Length).IsEqualTo(count);
        await Assert.That(values[0]).IsEqualTo((object)1);
        await Assert.That(values[1]).IsNull();
        await Assert.That(values[last]).IsEqualTo((object)count);
        await Assert.That(((object?[])rows[1]["samples"]!).Length).IsEqualTo(0);
        await Assert.That(rows[1]["site"]).IsEqualTo((object)string.Empty);
        foreach (var value in rows[last].Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Checks the explicit calendar independently of the library's date decoder.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DeclaresProlepticGregorianCalendar()
    {
        const int year = 1500;
        const int suffixLength = 2;
        const string calendar = "5802";
        await using var stream = new MemoryStream();
        object?[][] rows = [[new DateOnly(year, 1, 1)]];
        await OrcFile.WriteAsync(stream, [new("day", OrcColumnKind.Date)], rows.ToAsyncEnumerable());
        var file = stream.ToArray();
        var postscript = file.Length - file[^1] - 1;
        await Assert.That(Convert.ToHexString(file, postscript - suffixLength, suffixLength)).IsEqualTo(calendar);
    }
}
