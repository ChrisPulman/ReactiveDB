// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks escaped JSON paths and end-relative indexing.</summary>
public sealed class JsonPathEscapeTests
{
    /// <summary>Resolves quoted members, pointer escapes and reverse indices.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ResolvesPaths()
    {
        const int escapedValue = 2;
        const int first = 10;
        const int last = 20;
        using var document = JsonDocument.Parse("""{"a\".*":{"x":1},"a/b":{"~key":2},"items":[10,20]}""");
        await Assert.That(SqlJsonInspect.ResolvePath(document.RootElement, """$."a\".*".x""")!.Value.GetInt32()).IsEqualTo(1);
        await Assert.That(SqlJsonWildcard.Resolve(document.RootElement, """$."a\".*".*""")!.Count).IsEqualTo(1);
        await Assert.That(SqlJsonInspect.ResolvePath(document.RootElement, "/a~1b/~0key")!.Value.GetInt32()).IsEqualTo(escapedValue);
        await Assert.That(SqlJsonInspect.ResolvePath(document.RootElement, "$.items[#-1]")!.Value.GetInt32()).IsEqualTo(last);
        await Assert.That(SqlJsonInspect.ResolvePath(document.RootElement, "$.items[#-2]")!.Value.GetInt32()).IsEqualTo(first);
        await Assert.That(SqlJsonInspect.ResolvePath(document.RootElement, "$.items[#-3]")).IsNull();
        await Assert.That(SqlJsonInspect.ResolvePath(document.RootElement, "$.items[0]")!.Value.GetInt32()).IsEqualTo(first);
    }

    /// <summary>Rejects invalid syntax without indexing exceptions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsInvalidPaths()
    {
        using var document = JsonDocument.Parse("[1]");
        foreach (var path in new[] { "$[no]", "$.", "$[x]", "$[]", "$[#x]", "$[-1]", "$[+1]", "$[4294967296]", "$.\"bad\\", "$.\"unterminated" })
        {
            await Assert.That(() => SqlJsonInspect.ResolvePath(document.RootElement, path)).Throws<FormatException>();
        }
    }

    /// <summary>Shares reverse selections across SQL JSON functions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SqlReverseSelections()
    {
        const ulong length = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT json_extract('[1,2]','$[#-1]'), json_type('[1,2]','$[#-2]'), json_array_length('[[1],[2,3]]','$[#-1]'), json_extract('[]','$[#-1]')",
            [["2", "UBIGINT", length, null]]);
    }
}
