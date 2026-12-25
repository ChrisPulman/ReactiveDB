// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes files completely or not at all.</summary>
internal static class TextFile
{
    /// <summary>Writes a text file. An existing file stays as it is when the work fails or is canceled.</summary>
    /// <param name="path">File path.</param>
    /// <param name="write">Writes the text.</param>
    /// <param name="cancellationToken">Stops the work before the file is replaced.</param>
    /// <returns>Completion of the file.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task WriteAsync(string path, Func<TextWriter, Task> write, CancellationToken cancellationToken) => AtomicFile.ReplaceAsync(
        path,
        async file =>
        {
            var writer = new StreamWriter(file, false, new UTF8Encoding(false));
            await using (writer.ConfigureAwait(false))
            {
                await write(writer).ConfigureAwait(false);
            }
        },
        cancellationToken);
}
