// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Restores standalone checkpoint streams to new database files.</summary>
public static class DatabaseRestore
{
    /// <summary>Maximum transfer buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Validates and atomically publishes a caller-owned backup stream.</summary>
    /// <param name="source">Readable standalone backup; ownership remains with the caller.</param>
    /// <param name="destination">New checkpoint path; extensionless paths receive .dbrx.</param>
    /// <param name="schema">Registrations required to recover the checkpoint.</param>
    /// <param name="cancellationToken">Cancels transfer and validation before publication.</param>
    /// <returns>Completion of validated publication.</returns>
    /// <exception cref="IOException">The destination or its journal already exists, or its lease is unavailable.</exception>
    public static async ValueTask RestoreAsync(Stream source, string destination, DatabaseSchema schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentOutOfRangeException.ThrowIfEqual(source.CanRead, false, nameof(source));
        cancellationToken.ThrowIfCancellationRequested();
        var path = Path.GetFullPath(Path.HasExtension(destination) ? destination : destination + DatabaseFile.FileExtension);
        using var lease = File.OpenHandle($"{path}.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (File.Exists(path) || Directory.Exists($"{path}.wal") || File.Exists($"{path}.wal"))
        {
            throw new IOException("The restoration destination or its journal already exists.");
        }

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                var buffer = new byte[BufferSize];
                int count;
                long length = 0;
                while ((count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    length = ValidateLength(length, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                }

                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            using var document = await JournalFiles.ReadAsync(temporary, cancellationToken).ConfigureAwait(false);
            var checkpoint = schema.Read(document.RootElement, cancellationToken);
            _ = await SqlRelations.RestoreAsync(checkpoint, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Bounds staging to the largest supported checkpoint payload.</summary>
    /// <param name="length">Previously transferred bytes.</param>
    /// <param name="count">New chunk size.</param>
    /// <returns>The accumulated supported length.</returns>
    /// <exception cref="InvalidDataException">The checkpoint exceeds the supported length.</exception>
    internal static long ValidateLength(long length, int count)
    {
        if (length > Array.MaxLength - (long)count)
        {
            throw new InvalidDataException("The checkpoint exceeds the supported length.");
        }

        return length + count;
    }
}
