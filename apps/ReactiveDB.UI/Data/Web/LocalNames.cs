// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Turns names from a server into names that every file system accepts and that stay inside one folder.</summary>
internal sealed class LocalNames
{
    /// <summary>Largest name in UTF-8 bytes, which leaves room for the ending of an incomplete file.</summary>
    private const int LongestName = 150;

    /// <summary>Longest relative path before the folders are left out.</summary>
    private const int LongestPath = 180;

    /// <summary>Most folders inside each other before they are left out.</summary>
    private const int DeepestPath = 16;

    /// <summary>Stands for a character or name that a file system refuses.</summary>
    private const char Filler = '_';

    /// <summary>Characters that Windows refuses. They are replaced everywhere, so that files can be moved between computers.</summary>
    private static readonly SearchValues<char> Refused = SearchValues.Create("<>:\"/\\|?*");

    /// <summary>Names of devices on Windows.</summary>
    private static readonly SearchValues<string> Devices = SearchValues.Create(
        [
            "CON", "PRN", "AUX", "NUL", "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "CONIN$", "CONOUT$",
        ],
        StringComparison.OrdinalIgnoreCase);

    /// <summary>Relative paths of files and folders in use. Case is ignored, because some file systems do so.</summary>
    private readonly HashSet<string> _used = NativeWords.Set();

    /// <summary>Local folders by the exact folder on the server.</summary>
    private readonly Dictionary<string, string> _folders = new() { [string.Empty] = string.Empty };

    /// <summary>Makes a name safe.</summary>
    /// <param name="name">Name from a server or from the user.</param>
    /// <returns>A name without folders, control characters and reserved words. It is never empty.</returns>
    internal static string Safe(string name)
    {
        var text = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            var isRefused = rune.IsBmp && Refused.Contains((char)rune.Value);
            _ = isRefused || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                ? text.Append(Filler)
                : text.Append(rune);
        }

        var safe = Shorten(text.ToString().Trim().TrimEnd('.', ' '));
        return safe switch
        {
            "" => Filler.ToString(),
            ['.', ..] => $"{Filler}{safe}",
            _ when Devices.Contains(safe.Split('.')[0].TrimEnd()) => $"{Filler}{safe}",
            _ => safe,
        };
    }

    /// <summary>Explains why Windows cannot write a file with the name that the user typed. A colon would even hide the content behind a file with the part before it.</summary>
    /// <param name="path">Path or name.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? WindowsProblem(string path)
    {
        var name = path[(Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\')) + 1)..];
        return name.AsSpan().ContainsAny(Refused) || Devices.Contains(name.Split('.')[0].TrimEnd())
            ? $"Windows does not accept this name. Enter another one, such as {Safe(name)}."
            : null;
    }

    /// <summary>Reserves a path for an object.</summary>
    /// <param name="name">Name on the server, with slashes between folders.</param>
    /// <returns>A relative path with the separators of this system that no other object has.</returns>
    internal string Add(string name)
    {
        var end = name.LastIndexOf('/');
        var file = Safe(name[(end + 1)..]);
        var folder = end <= 0 || name.AsSpan().Count('/') > DeepestPath ? string.Empty : Folder(name[..end]);
        return Reserve(folder.Length + file.Length > LongestPath ? string.Empty : folder, file);
    }

    /// <summary>Shortens a name at its end, but keeps the extensions that tell the format.</summary>
    /// <param name="name">Name.</param>
    /// <returns>A name that fits.</returns>
    private static string Shorten(string name)
    {
        if (Encoding.UTF8.GetByteCount(name) <= LongestName)
        {
            return name;
        }

        var stem = FileCompression.Stem(name);
        var extension = name[stem.Length..];
        var free = Math.Max(0, LongestName - Encoding.UTF8.GetByteCount(extension));
        var start = new StringBuilder();
        foreach (var rune in stem.EnumerateRunes())
        {
            free -= rune.Utf8SequenceLength;
            if (free < 0)
            {
                break;
            }

            _ = start.Append(rune);
        }

        return start.Length == 0 ? $"{Filler}" : $"{start}{extension}";
    }

    /// <summary>Finds or creates the local folder of a folder on the server.</summary>
    /// <param name="name">Folders with slashes between them.</param>
    /// <returns>Relative path.</returns>
    private string Folder(string name)
    {
        if (_folders.TryGetValue(name, out var known))
        {
            return known;
        }

        var end = name.LastIndexOf('/');
        var parent = end < 0 ? string.Empty : Folder(name[..end]);
        var folder = Reserve(parent, Safe(name[(end + 1)..]));
        _folders.Add(name, folder);
        return folder;
    }

    /// <summary>Adds a number to a name that is in use.</summary>
    /// <param name="folder">Relative folder, or an empty string.</param>
    /// <param name="name">Safe name.</param>
    /// <returns>Relative path.</returns>
    private string Reserve(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        var stem = FileCompression.Stem(name);
        for (var number = 2; !_used.Add(path); number++)
        {
            path = Path.Combine(folder, $"{stem}-{number.ToString(CultureInfo.InvariantCulture)}{name[stem.Length..]}");
        }

        return path;
    }
}
