// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Platform;

/// <summary>Edits default applications in a freedesktop.org mimeapps.list, leaving all other text unchanged.</summary>
internal static class MimeAppsList
{
    /// <summary>The section holding default applications.</summary>
    private const string Section = "[Default Applications]";

    /// <summary>Separates applications in one entry.</summary>
    private const char Separator = ';';

    /// <summary>Puts an application first for a media type, keeping the others as fallbacks.</summary>
    /// <param name="content">The current file content.</param>
    /// <param name="mediaType">The media type.</param>
    /// <param name="desktopId">The desktop file identifier.</param>
    /// <returns>The new content.</returns>
    internal static string SetDefault(string content, string mediaType, string desktopId)
    {
        var lines = Rewrite(content, mediaType, desktopId, keep: true, out var section, out var found);
        if (found)
        {
            return string.Join('\n', lines);
        }

        var ending = content.Contains("\r\n", StringComparison.Ordinal) ? "\r" : string.Empty;
        var entry = $"{mediaType}={desktopId}{Separator}{ending}";
        if (section >= 0)
        {
            lines.Insert(section + 1, entry);
            return string.Join('\n', lines);
        }

        var gap = content.Length switch
        {
            0 => string.Empty,
            _ when content.EndsWith('\n') => $"{ending}\n",
            _ => $"{ending}\n{ending}\n",
        };
        return $"{content}{gap}{Section}{ending}\n{entry}\n";
    }

    /// <summary>Removes an application from the defaults of a media type.</summary>
    /// <param name="content">The current file content.</param>
    /// <param name="mediaType">The media type.</param>
    /// <param name="desktopId">The desktop file identifier.</param>
    /// <returns>The new content.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string RemoveDefault(string content, string mediaType, string desktopId) =>
        string.Join('\n', Rewrite(content, mediaType, desktopId, keep: false, out _, out _));

    /// <summary>Rewrites every entry for a media type in the default applications section.</summary>
    /// <param name="content">The current file content.</param>
    /// <param name="mediaType">The media type.</param>
    /// <param name="desktopId">The desktop file identifier.</param>
    /// <param name="keep">Whether the application is placed first rather than removed.</param>
    /// <param name="section">Receives the first section header line, or -1.</param>
    /// <param name="found">Receives whether an entry exists.</param>
    /// <returns>The lines, without their line feeds.</returns>
    private static List<string> Rewrite(string content, string mediaType, string desktopId, bool keep, out int section, out bool found)
    {
        section = -1;
        found = false;
        var inside = false;
        var lines = new List<string>();
        foreach (var line in content.Split('\n'))
        {
            var text = line.AsSpan().Trim();
            if (text.StartsWith('['))
            {
                inside = text.SequenceEqual(Section);
                if (inside && section < 0)
                {
                    section = lines.Count;
                }
            }
            else if (inside && IsEntry(text, mediaType))
            {
                found = true;
                if (Replace(line, desktopId, keep) is { } replacement)
                {
                    lines.Add(replacement);
                }

                continue;
            }

            lines.Add(line);
        }

        return lines;
    }

    /// <summary>Determines whether a line assigns a media type.</summary>
    /// <param name="text">The trimmed line.</param>
    /// <param name="mediaType">The media type.</param>
    /// <returns>Whether the key matches.</returns>
    private static bool IsEntry(ReadOnlySpan<char> text, string mediaType)
    {
        var separator = text.IndexOf('=');
        return separator >= 0 && text[..separator].TrimEnd().SequenceEqual(mediaType);
    }

    /// <summary>Changes the applications of one entry.</summary>
    /// <param name="line">The complete line.</param>
    /// <param name="desktopId">The desktop file identifier.</param>
    /// <param name="keep">Whether the application is placed first rather than removed.</param>
    /// <returns>The new line, or <see langword="null"/> when no application remains.</returns>
    private static string? Replace(string line, string desktopId, bool keep)
    {
        var start = line.IndexOf('=') + 1;
        List<string> applications = [.. line[start..].Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        var position = applications.IndexOf(desktopId);
        if (keep ? position == 0 : position < 0)
        {
            return line;
        }

        _ = applications.RemoveAll(application => application == desktopId);
        if (keep)
        {
            applications.Insert(0, desktopId);
        }

        var ending = line.EndsWith('\r') ? "\r" : string.Empty;
        return applications.Count == 0 ? null : $"{line[..start]}{string.Join(Separator, applications)}{Separator}{ending}";
    }
}
