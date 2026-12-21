// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises wide-offset Arrow IPC input and managed export.</summary>
internal static class ArrowWideChecks
{
    /// <summary>Reads an independent LargeUtf8 stream and round-trips its batch through managed export.</summary>
    /// <returns>Whether the original and exported values match.</returns>
    /// <remarks>The bytes are large-utf8.arrows from docs/arrow-ipc/Generate.cs.</remarks>
    internal static async Task<bool> VerifyAsync()
    {
        const string encoded =
            "/////2AAAAAQAAAAAAAKAAwABgAFAAgACgAAAAABBAAMAAAACAAIAAAABAAIAAAABAAAAAEAAAAQAAAADAAQAAgABgAHAAwADAAAAAAAARQQAAAACAAAAAQABAAEAAAAAwAAAGJpZwD/////mAAAABQAAAAAAAAADAAWAAYABQAIAAwADAAAAAADBAAYAAAAgAAAAAAAAAAAAAoAGAAMAAQACAAKAAAATAAAABAAAAABAAAAAAAAAAAAAAADAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAABAAAAAAAAAAEAAAAAAAAAAAAAAAAEAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAHoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD/////AAAAAA==";
        var token = CancellationToken.None;
        await using var input = new MemoryStream(Convert.FromBase64String(encoded), false);
        var batch = await ArrowIpc.ReadBatchesAsync(input, token).SingleAsync(token).ConfigureAwait(false);
        if (batch.Length != 1 || batch.GetValue(0, 0) is not "z")
        {
            return false;
        }

        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(batch, output, token).ConfigureAwait(false);
        output.Position = 0;
        var result = await ArrowIpc.ReadBatchesAsync(output, token).SingleAsync(token).ConfigureAwait(false);
        return result.Length == 1 && result.GetValue(0, 0) is "z";
    }
}
