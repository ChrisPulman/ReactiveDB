// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks independently authenticated malformed recovery envelopes.</summary>
public sealed class RecoveryFramingTests
{
    /// <summary>Rejects corrupt checkpoints after checksum verification.</summary>
    /// <param name="json">Malformed checkpoint.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("{}")]
    [Arguments("[]")]
    [Arguments("[null,0]")]
    [Arguments("[\"ReactiveDB/1\",null]")]
    [Arguments("[\"ReactiveDB/1\",1.5]")]
    [Arguments("[\"ReactiveDB/1\",-1]")]
    [Arguments("[\"unknown\",0]")]
    [Arguments("[\"ReactiveDB/Checkpoint2\",0]")]
    [Arguments("[\"ReactiveDB/Checkpoint2\",0,null]")]
    [Arguments("[\"ReactiveDB/Checkpoint2\",0,\"bad\"]")]
    [Arguments("[\"ReactiveDB/1\",0,null]")]
    [Arguments("[\"ReactiveDB/1\",0,[]]")]
    [Arguments("[\"ReactiveDB/1\",0,[null]]")]
    [Arguments("[\"ReactiveDB/1\",0,[\"\",0,[]]]")]
    [Arguments("[\"ReactiveDB/1\",0,[0,0,[]]]")]
    [Arguments("[\"ReactiveDB/1\",0,[\"a\",0,[]],[\"A\",0,[]]]")]
    [Arguments("[\"ReactiveDB/1\",0,[\"a\"]]")]
    [Arguments("[\"ReactiveDB/1\",0,[\"a\",0,[],[],0]]")]
    [Arguments("[\"ReactiveDB/1\",0,[null,\"s\"]]")]
    [Arguments("[\"ReactiveDB/1\",0,[\"a\",[],0]]")]
    [Arguments("[\"ReactiveDB/1\",0,[\"a\",null,0,[],[]]]")]
    public async Task RejectsCheckpoint(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            await File.WriteAllBytesAsync(path, [.. SHA256.HashData(bytes), .. bytes]);
            using var document = await JournalFiles.ReadAsync(path, CancellationToken.None);
            await Assert.That(() => new DatabaseSchema().Read(document.RootElement, CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Validates journal and optional table record shapes.</summary>
    /// <param name="entry">Entry fragment.</param>
    /// <param name="valid">Expected framing validity.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("", true)]
    [Arguments(",[\"a\"]", true)]
    [Arguments(",[\"a\",[]]", true)]
    [Arguments(",[\"a\",\"sql\",0,[]]", true)]
    [Arguments(",[\"a\",\"sql\",0,[],[]]", true)]
    [Arguments(",[\"a\",null,0,[],[]]", true)]
    [Arguments(",[\"a\",null,0,[],[],[]]", true)]
    [Arguments(",[\"a\",0,[]]", true)]
    [Arguments(",[\"a\",0,[],[]]", true)]
    [Arguments(",[null,\"s\"]", true)]
    [Arguments(",[null,\"s\",1,1,1,10,false]", true)]
    [Arguments(",[null,\"s\",1,1,1,10,false,1]", true)]
    [Arguments(",[null,\"s\",1,1,1,10,false],[null,\"S\"]", false)]
    [Arguments(",[\"a\",null,0,[]]", false)]
    [Arguments(",[\"a\",\"sql\",0]", false)]
    [Arguments(",[\"a\",[],0]", false)]
    [Arguments(",[\"a\",false,[]]", false)]
    public async Task JournalShapes(string entry, bool valid)
    {
        using var document = JsonDocument.Parse($"[\"ReactiveDB/WAL1\",1,\"00000000-0000-0000-0000-000000000001\",\"00000000-0000-0000-0000-000000000002\"{entry}]");
        if (valid)
        {
            _ = RecoveryFraming.Validate(document.RootElement, true, CancellationToken.None);
            await Assert.That(valid).IsTrue();
        }
        else
        {
            await Assert.That(() => RecoveryFraming.Validate(document.RootElement, true, CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Rejects malformed journal headers.</summary>
    /// <param name="json">Invalid header.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("[\"ReactiveDB/WAL1\",0]")]
    [Arguments("[\"ReactiveDB/WAL1\",0,\"00000000-0000-0000-0000-000000000001\"]")]
    [Arguments("[\"ReactiveDB/WAL1\",0,\"00000000-0000-0000-0000-000000000001\",null]")]
    [Arguments("[\"ReactiveDB/WAL1\",0,\"00000000-0000-0000-0000-000000000001\",\"bad\"]")]
    public async Task RejectsJournalHeader(string json)
    {
        using var document = JsonDocument.Parse(json);
        await Assert.That(() => RecoveryFraming.Validate(document.RootElement, true, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
