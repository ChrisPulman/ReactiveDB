// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

var folder = Path.GetFullPath("artifacts/update-desktop-proof/server");

const int Port = 38_671;

using var listener = new TcpListener(IPAddress.Loopback, Port);

listener.Start();

while (true)
{
    using var connection = await listener.AcceptTcpClientAsync();
    await using var stream = connection.GetStream();
    using var reader = new StreamReader(stream, Encoding.ASCII, false, leaveOpen: true);
    var request = await reader.ReadLineAsync();
    while (await reader.ReadLineAsync() is { Length: > 0 } headerLine)
    {
        _ = headerLine.Length;
    }

    var name = request?.Split(' ')[1].TrimStart('/') ?? string.Empty;
    await File.AppendAllTextAsync(Path.Combine(folder, "requests.log"), $"{name}\n");
    var path = Path.Combine(folder, Path.GetFileName(name));
    var exists = File.Exists(path);
    var bytes = exists ? await File.ReadAllBytesAsync(path) : [];
    var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {(exists ? "200 OK" : "404 Not Found")}\r\nContent-Length: {bytes.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n");
    await stream.WriteAsync(header);
    await stream.WriteAsync(bytes);
}
