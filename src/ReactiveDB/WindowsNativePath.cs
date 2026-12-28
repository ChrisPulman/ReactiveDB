// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts absolute Windows paths for native APIs without the legacy MAX_PATH limit.</summary>
internal static class WindowsNativePath
{
    /// <summary>Prefixes an absolute path after managed full-path resolution has normalized relative components.</summary>
    /// <param name="path">An absolute local, UNC, or device path.</param>
    /// <returns>The extended local or UNC path, preserving existing device namespaces.</returns>
    internal static string FromFullPath(string path)
    {
        path = path.Replace('/', '\\');
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return path;
        }

        const string unc = @"\\";
        return path.StartsWith(unc, StringComparison.Ordinal) ? string.Concat(@"\\?\UNC\", path.AsSpan(unc.Length)) : @"\\?\" + path;
    }
}
