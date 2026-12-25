// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Platform;

/// <summary>Reads and changes a small file of the profile that several windows can use at the same time. The caller never starts a change before the previous one ended.</summary>
/// <typeparam name="T">Content of the file.</typeparam>
/// <param name="path">File.</param>
/// <param name="parse">Reads the content. It throws a <see cref="JsonException"/> when the file is damaged.</param>
/// <param name="format">Writes the content.</param>
internal sealed class ProfileFile<T>(string path, Func<byte[], T?> parse, Func<T, byte[]> format)
    where T : class
{
    /// <summary>End of the name that a damaged file is kept under.</summary>
    private const string KeptEnding = ".unreadable";

    /// <summary>Changes that wait for a file which cannot be used at the moment. The oldest ones are given up after that.</summary>
    private const int MaximumWaiting = 100;

    /// <summary>Changes that were not saved yet.</summary>
    private readonly List<Func<T, T>> _waiting = [];

    /// <summary>Latest known content.</summary>
    private T? _content;

    /// <summary>Time of the latest known content.</summary>
    private DateTime _written;

    /// <summary>Reads the file. A damaged one is copied first, because the next change replaces it.</summary>
    /// <param name="content">Content with the changes that were not saved yet, or null when the file is missing or damaged.</param>
    /// <returns>Whether the file may be replaced. One that exists and cannot be read or copied at the moment must stay as it is.</returns>
    internal bool TryRead(out T? content)
    {
        content = null;
        try
        {
            if (!File.Exists(path))
            {
                return true;
            }

            var written = File.GetLastWriteTimeUtc(path);
            if (_content is null || written != _written)
            {
                (_content, _written) = (parse(File.ReadAllBytes(path)), written);
            }

            content = _content is null ? null : Resume(_content);
            return true;
        }
        catch (JsonException error)
        {
            System.Diagnostics.Trace.TraceWarning($"{path} was not understood: {error.Message}");
            return TryKeep();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"{path} was not read: {error.Message}");
            return false;
        }
    }

    /// <summary>Applies a change to the present content, which another window can have changed.</summary>
    /// <param name="change">Change.</param>
    /// <param name="content">Content after the change when there is no file yet.</param>
    /// <returns>Content of the file.</returns>
    /// <exception cref="IOException">The file cannot be used at the moment. It is unchanged, and the next change includes this one.</exception>
    internal async Task<T> ChangeAsync(Func<T, T> change, T content)
    {
        try
        {
            // Reading and writing never happen on the interface thread.
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
            AtomicFile.CreatePrivateFolder(folder);
            await using var turn = await ProfileLock.EnterAsync(folder).ConfigureAwait(false);

            // Two changes within a few milliseconds can leave the same time on the file, so the time does not prove that it is the known one.
            _content = null;
            if (!TryRead(out var present))
            {
                throw new IOException($"'{Path.GetFileName(path)}' cannot be read at the moment, so the change was not saved.");
            }

            var changed = present is null ? content : change(present);
            _ = await AtomicFile.WritePrivateAsync(path, format(changed), CancellationToken.None).ConfigureAwait(false);
            (_content, _written) = (changed, File.GetLastWriteTimeUtc(path));
            _waiting.Clear();
            return changed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (_waiting.Count == MaximumWaiting)
            {
                _waiting.RemoveAt(0);
            }

            _waiting.Add(change);
            throw;
        }
    }

    /// <summary>Applies the changes that were not saved yet.</summary>
    /// <param name="content">Present content.</param>
    /// <returns>The new content.</returns>
    private T Resume(T content)
    {
        foreach (var change in _waiting)
        {
            content = change(content);
        }

        return content;
    }

    /// <summary>Copies a damaged file.</summary>
    /// <returns>Whether there is a copy.</returns>
    private bool TryKeep()
    {
        try
        {
            File.Copy(path, path + KeptEnding, true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning($"{path} was not copied: {error.Message}");
            return false;
        }
    }
}
