// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Stored;

/// <summary>A SQL file that an editor shows.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Written">Time of the version that was read or written last.</param>
internal sealed record SqlFile(string Path, DateTime Written)
{
    /// <summary>File extension with its period.</summary>
    internal const string Extension = ".sql";

    /// <summary>Largest file that an editor opens.</summary>
    private const long LargestFile = 64L << 20;

    /// <summary>Encoding of files without a mark.</summary>
    private static readonly UTF8Encoding Plain = new(false);

    /// <summary>The same encoding, which refuses text of another one.</summary>
    private static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>Reports whether a path names a SQL file.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Whether an editor opens it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(string path) => System.IO.Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a file.</summary>
    /// <param name="path">Local path.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The file and its text.</returns>
    /// <exception cref="InputException">The file is too large for an editor.</exception>
    internal static async Task<(SqlFile File, string Text)> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var file = new FileInfo(path);
        if (file.Length > LargestFile)
        {
            throw new InputException($"{file.Name} has {StatusText.Size(file.Length)}. An editor opens files up to {StatusText.Size(LargestFile)}.");
        }

        var written = file.LastWriteTimeUtc;
        var (_, text) = await DecodeAsync(path, cancellationToken).ConfigureAwait(false);
        return (new(file.FullName, written), text);
    }

    /// <summary>Reports whether another program changed the file since it was read.</summary>
    /// <returns>Whether writing would remove those changes.</returns>
    internal bool IsChangedOutside() => File.Exists(Path) && File.GetLastWriteTimeUtc(Path) != Written;

    /// <summary>Replaces the file and keeps its encoding. One that cannot store a new letter is replaced by UTF-8.</summary>
    /// <param name="text">New text.</param>
    /// <param name="cancellationToken">Stops the writing before the file is replaced.</param>
    /// <returns>The stored file.</returns>
    internal async Task<SqlFile> WriteAsync(string text, CancellationToken cancellationToken)
    {
        var (encoding, _) = File.Exists(Path) ? await DecodeAsync(Path, cancellationToken).ConfigureAwait(false) : (Plain, text);
        if (encoding.GetString(encoding.GetBytes(text)) != text)
        {
            encoding = Plain;
        }

        byte[] content = [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
        _ = await AtomicFile.WriteIfChangedAsync(Path, content, cancellationToken).ConfigureAwait(false);
        return this with { Written = File.GetLastWriteTimeUtc(Path) };
    }

    /// <summary>Reads a file as UTF-8 or as its mark says. Text that is not valid comes from an older Windows program.</summary>
    /// <param name="path">Local path.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The encoding and the text.</returns>
    private static async Task<(Encoding Encoding, string Text)> DecodeAsync(string path, CancellationToken cancellationToken)
    {
        var content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            using var reader = new StreamReader(new MemoryStream(content), Strict, true);
            var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            return (ReferenceEquals(reader.CurrentEncoding, Strict) ? Plain : reader.CurrentEncoding, text);
        }
        catch (DecoderFallbackException)
        {
            var windows = TextHead.Decoder(TextEncoding.Windows);
            return (windows, windows.GetString(content));
        }
    }
}
