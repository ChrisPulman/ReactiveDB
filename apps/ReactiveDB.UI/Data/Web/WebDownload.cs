// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Stores files from a web server on this computer, part by part.</summary>
internal static class WebDownload
{
    /// <summary>Bytes in which the start of a web page is searched.</summary>
    private const int HeadLength = 512;

    /// <summary>First words of web pages.</summary>
    private static readonly string[] PageStarts = ["<!doctype html", "<html"];

    /// <summary>Stores a file under its final name after all of it has arrived. An incomplete file never stays.</summary>
    /// <param name="web">File on the server.</param>
    /// <param name="version">Version to store.</param>
    /// <param name="path">Final path.</param>
    /// <param name="replaces">Whether an existing file is replaced.</param>
    /// <param name="progress">Receives the number of bytes.</param>
    /// <param name="cancellationToken">Stops the download.</param>
    /// <returns>Completion of the download.</returns>
    /// <exception cref="InputException">The file was changed on the server, or the connection was lost.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    internal static async Task SaveAsync(WebSource web, HttpObject version, string path, bool replaces, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var partial = BackupFiles.PartialOf(path);
        try
        {
            await CopyAsync(new(version, web.OpenAsync), partial, new ByteProgress(progress, version.Length), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!replaces && File.Exists(path))
            {
                throw new InputException("A file with this name appeared in the folder meanwhile, and it is not replaced. Download the file again with another name.");
            }

            if (replaces)
            {
                await AtomicFile.MoveAsync(partial, AtomicFile.Resolve(path)).ConfigureAwait(false);
            }
            else
            {
                File.Move(partial, path);
            }
        }
        catch (InputException problem)
        {
            // Several downloads can run at the same time.
            throw new InputException($"{Path.GetFileName(path)} was not downloaded. {problem.Message}", problem);
        }
        finally
        {
            Remove(partial);
        }
    }

    /// <summary>Copies a file to a new local file.</summary>
    /// <param name="reader">File on the server.</param>
    /// <param name="path">New file.</param>
    /// <param name="received">Receives the number of bytes of each part.</param>
    /// <param name="cancellationToken">Stops copying.</param>
    /// <returns>Completion of the copy. After a failure, the caller removes the file.</returns>
    /// <exception cref="InputException">The file is a web page, was changed, or cannot be read any more.</exception>
    internal static async Task CopyAsync(WebReader reader, string path, IProgress<long> received, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 0, FileOptions.Asynchronous);
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Clamp(reader.Length, 1, WebReader.LargestPart));
        try
        {
            for (long position = 0; position < reader.Length;)
            {
                var count = await reader.ReadAsync(position, buffer, cancellationToken).ConfigureAwait(false);
                if (position == 0 && IsPage(buffer.AsSpan(0, Math.Min(count, HeadLength))))
                {
                    throw new InputException("This is the address of a web page, not of a data file. Open the page in a browser, and copy the address of the download from there.");
                }

                await file.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                position += count;
                received.Report(count);
            }

            await file.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Removes an incomplete file.</summary>
    /// <param name="path">File, which may not exist.</param>
    internal static void Remove(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The failure that ended the download says more than this one, for example that the drive is gone.
        }
    }

    /// <summary>Recognizes a web page, which servers often send instead of a file.</summary>
    /// <param name="head">First bytes.</param>
    /// <returns>Whether it is one.</returns>
    private static bool IsPage(ReadOnlySpan<byte> head)
    {
        var text = Encoding.Latin1.GetString(head.StartsWith(Encoding.UTF8.Preamble) ? head[Encoding.UTF8.Preamble.Length..] : head).TrimStart();
        return Array.Exists(PageStarts, start => text.StartsWith(start, StringComparison.OrdinalIgnoreCase));
    }
}
