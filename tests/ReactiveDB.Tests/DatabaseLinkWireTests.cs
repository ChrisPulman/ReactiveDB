// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Direction and framing boundaries of reactive V1 messages.</summary>
public sealed class DatabaseLinkWireTests
{
    /// <summary>Truncated header.</summary>
    private static readonly byte[] ShortHeader = [1];

    /// <summary>Rejects invalid identifiers, unexpected bodies, versions and operation names.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsMalformedMessages()
    {
        await CheckInvalidAsync(DatabaseLinkKind.Ping, 1, 0, [], true);
        await CheckInvalidAsync(DatabaseLinkKind.Pong, 0, 0, [], true);
        await CheckInvalidAsync(DatabaseLinkKind.Ping, 0, 0, [], false);
        await CheckInvalidAsync(DatabaseLinkKind.Update, 1, -1, [1], false);
        await CheckInvalidAsync(DatabaseLinkKind.Execute, 0, 0, [1], true);
        await CheckInvalidAsync(DatabaseLinkKind.Subscribe, 1, 0, [], true);
        await CheckInvalidAsync(DatabaseLinkKind.Subscribe, 1, 0, [byte.MaxValue], true);
        await CheckInvalidAsync(DatabaseLinkKind.Unsubscribe, 1, 0, [1], true);
        await CheckInvalidAsync(DatabaseLinkKind.Completed, 1, 1, [], false);
        await CheckInvalidAsync(default, 1, 0, [], true);
        await CheckInvalidAsync((DatabaseLinkKind)byte.MaxValue, 1, 0, [], false);
    }

    /// <summary>Bounds writes and rejects short headers before decoding fields.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsInvalidLengths()
    {
        await using var buffer = new MemoryStream();
        var token = CancellationToken.None;
        var large = new byte[DatabaseLinkWire.MaximumPayloadLength + 1];
        await Assert.That(async () => await DatabaseLinkWire.WriteAsync(buffer, DatabaseLinkKind.Result, 1, 0, large, token)).Throws<InvalidDataException>();
        await DatabaseLinkFrame.WriteAsync(buffer, ShortHeader, token);
        buffer.Position = 0;
        await Assert.That(async () => await DatabaseLinkWire.ReadAsync(buffer, true, token)).Throws<InvalidDataException>();
    }

    /// <summary>Pins the V1 bytes, so that applications built with earlier versions stay compatible.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task KeepsVersionOneBytes()
    {
        const int id = 7;
        const long version = 258;
        await using var buffer = new MemoryStream();
        await DatabaseLinkFrame.WriteAsync(buffer, DatabaseLinkFrame.Request("reactivedb.subscribe"), CancellationToken.None);
        await Assert.That(Convert.ToHexString(buffer.ToArray())).IsEqualTo("0000001501726561637469766564622E737562736372696265");
        buffer.SetLength(0);
        await DatabaseLinkWire.WriteAsync(buffer, DatabaseLinkKind.Subscribe, id, 0, "rows"u8.ToArray(), CancellationToken.None);
        await Assert.That(Convert.ToHexString(buffer.ToArray())).IsEqualTo("0000001101000000070000000000000000726F7773");
        buffer.SetLength(0);
        await DatabaseLinkWire.WriteAsync(buffer, DatabaseLinkKind.Update, id, version, "[]"u8.ToArray(), CancellationToken.None);
        await Assert.That(Convert.ToHexString(buffer.ToArray())).IsEqualTo("0000000F070000000700000000000001025B5D");
    }

    /// <summary>Rejects commands, unregistered names and reserved selectors at registration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsInvalidRegistrations()
    {
        var db = new Database();
        var queries = new Dictionary<string, string>();
        var commands = new Dictionary<string, string> { ["run"] = "DELETE FROM orders" };
        await Assert.That(() => new DatabaseLinkServer(db, queries, commands, static (_, _, _) => ValueTask.FromResult(true), ["run"])).Throws<ArgumentException>();
        await Assert.That(() => new DatabaseLinkServer(db, queries, commands, static (_, _, _) => ValueTask.FromResult(true), ["missing"])).Throws<ArgumentException>();
        queries.Add("reactivedb.subscribe", "SELECT 1");
        await Assert.That(() => new DatabaseLinkServer(db, queries, commands, static (_, _, _) => ValueTask.FromResult(true), [])).Throws<ArgumentException>();
    }

    /// <summary>Writes an invalid message through a correctly framed stream.</summary>
    /// <param name="kind">Message type.</param>
    /// <param name="id">Correlation ID.</param>
    /// <param name="version">Database version.</param>
    /// <param name="payload">Message data.</param>
    /// <param name="request">Expected direction.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckInvalidAsync(DatabaseLinkKind kind, int id, long version, byte[] payload, bool request)
    {
        await using var buffer = new MemoryStream();
        var token = CancellationToken.None;
        await DatabaseLinkWire.WriteAsync(buffer, kind, id, version, payload, token);
        buffer.Position = 0;
        await Assert.That(async () => await DatabaseLinkWire.ReadAsync(buffer, request, token)).Throws<InvalidDataException>();
    }
}
