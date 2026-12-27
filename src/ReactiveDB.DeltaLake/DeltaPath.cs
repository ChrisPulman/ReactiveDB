// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Restricts log paths to the table directory.</summary>
internal static class DeltaPath
{
    /// <summary>Rejects absolute or escaping paths before invoking a data resolver.</summary>
    /// <param name="path">The escaped action path.</param>
    /// <exception cref="FormatException">The path escapes its resource scope.</exception>
    internal static void Validate(string path)
    {
        var decoded = Uri.UnescapeDataString(path);
        if (string.IsNullOrWhiteSpace(decoded) || decoded.Contains(':') || decoded.Contains('\\') || decoded.StartsWith('/'))
        {
            throw new FormatException("Delta data paths must be safe relative paths.");
        }

        foreach (var segment in decoded.Split('/'))
        {
            if (segment is ".." or "." or "")
            {
                throw new FormatException("Delta path contains an unsafe segment.");
            }
        }
    }
}
