// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Transfer;

/// <summary>Keeps pasted text in a private temporary file, so that it is read like every other file.</summary>
internal sealed class PastedText : IDisposable
{
    /// <summary>Folder that only this user can read, or null before the first text.</summary>
    private DirectoryInfo? _folder;

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            _folder?.Delete(true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The file can still be open for a moment. The system removes temporary files later.
            _folder = null;
        }
    }

    /// <summary>Writes the text.</summary>
    /// <param name="text">Pasted text.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Path of the file, whose extension tells the format.</returns>
    internal async Task<string> WriteAsync(string text, CancellationToken cancellationToken)
    {
        _folder ??= Directory.CreateTempSubdirectory("reactivedb-");
        var name = text.AsSpan().TrimStart() is ['[' or '{', ..] ? "pasted.json" : "pasted.csv";
        var path = Path.Combine(_folder.FullName, name);
        await File.WriteAllTextAsync(path, text, cancellationToken).ConfigureAwait(false);
        return path;
    }
}
