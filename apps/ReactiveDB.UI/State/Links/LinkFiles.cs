// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace ReactiveDB.UI.State.Links;

/// <summary>
/// Keeps the files of shared databases and saved connections beside the preferences. Only the owner can read them, because some hold private
/// keys. Without a folder everything stays in memory.
/// </summary>
/// <param name="folder">Folder, or null to keep everything in memory.</param>
internal sealed class LinkFiles(string? folder)
{
    /// <summary>Rights of the owner and nobody else for the folder.</summary>
    private const UnixFileMode FolderMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Rights of the owner and nobody else for a file.</summary>
    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Ending of the copy of a file that cannot be read.</summary>
    private const string DamagedEnding = ".damaged";

    /// <summary>Content by name while there is no folder.</summary>
    private readonly ConcurrentDictionary<string, byte[]> _memory = new();

    /// <summary>Gets the folder, or null when everything stays in memory.</summary>
    internal string? Folder => folder;

    /// <summary>Replaces a file that holds a private key. A reader sees the old or the new content, and nobody else can read it at any moment.</summary>
    /// <param name="path">Path.</param>
    /// <param name="content">Content.</param>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">The file cannot be written. The message names the path and not the temporary file.</exception>
    internal static void WritePrivate(string path, byte[] content)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } parent && !Directory.Exists(parent))
        {
            throw new DirectoryNotFoundException($"The folder '{parent}' does not exist. Choose another one, or create it first.");
        }

        var temporary = $"{path}.{Path.GetRandomFileName()}.tmp";
        try
        {
            var options = new FileStreamOptions { Mode = System.IO.FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = FileMode;
            }

            using (var stream = new FileStream(temporary, options))
            {
                stream.Write(content);
            }

            File.Move(temporary, path, true);
        }
        catch (UnauthorizedAccessException error) when (File.Exists(temporary))
        {
            // Windows does not name the file, and denies access also while another program reads it.
            throw new IOException($"'{path}' cannot be replaced. Close programs that use it, and check that you can change it.", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException && error.Message.Contains(temporary, StringComparison.Ordinal))
        {
            throw new IOException($"'{path}' cannot be written. {error.Message.Replace(temporary, path, StringComparison.Ordinal)}", error.HResult);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Reads a file.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Its content, or null when it does not exist.</returns>
    internal byte[]? Read(string name)
    {
        if (folder is null)
        {
            return _memory.GetValueOrDefault(name);
        }

        var path = Path.Combine(folder, name);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    /// <summary>Replaces a file.</summary>
    /// <param name="name">File name.</param>
    /// <param name="content">Content.</param>
    internal void Write(string name, byte[] content)
    {
        if (folder is null)
        {
            _memory[name] = content;
            return;
        }

        CreateFolder(folder);
        WritePrivate(Path.Combine(folder, name), content);
    }

    /// <summary>Copies a file that cannot be read, so that its content is not lost when it is replaced.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Path of the copy.</returns>
    internal string Keep(string name)
    {
        var path = Path.Combine(folder!, name);
        File.Copy(path, path + DamagedEnding, true);
        return path + DamagedEnding;
    }

    /// <summary>Deletes a file if it exists.</summary>
    /// <param name="name">File name.</param>
    internal void Delete(string name)
    {
        if (folder is null)
        {
            _ = _memory.TryRemove(name, out _);
        }
        else if (Directory.Exists(folder))
        {
            File.Delete(Path.Combine(folder, name));
        }
    }

    /// <summary>Finds files by the start of their names.</summary>
    /// <param name="prefix">Start of the names.</param>
    /// <returns>File names.</returns>
    internal IReadOnlyList<string> Find(string prefix)
    {
        var names = new List<string>();
        foreach (var name in folder is null ? _memory.Keys : Stored(folder))
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Lists every complete file.</summary>
    /// <param name="path">Folder.</param>
    /// <returns>File names.</returns>
    private static IEnumerable<string> Stored(string path)
    {
        if (!Directory.Exists(path))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(path, "*.json"))
        {
            yield return Path.GetFileName(file);
        }
    }

    /// <summary>Creates the folder. The profile of a Windows user is already closed to other users.</summary>
    /// <param name="path">Folder.</param>
    private static void CreateFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(path);
        }
        else
        {
            _ = Directory.CreateDirectory(path, FolderMode);
        }
    }
}
