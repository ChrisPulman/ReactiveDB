// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>A request that the test server received.</summary>
/// <param name="Method">Method.</param>
/// <param name="Target">Path and query exactly as they were sent.</param>
/// <param name="Headers">Headers without regard to case.</param>
internal sealed record WebRequest(string Method, string Target, Dictionary<string, string> Headers)
{
    /// <summary>Header with the wanted part.</summary>
    private const string RangeHeader = "Range";

    /// <summary>Gets the path as it was sent.</summary>
    internal string Path => Target.Split('?')[0];

    /// <summary>Gets the query as it was sent, or an empty string.</summary>
    internal string Query => Target.Contains('?') ? Target[(Target.IndexOf('?') + 1)..] : string.Empty;

    /// <summary>Gets the size of the content.</summary>
    internal int Length => Headers.TryGetValue("Content-Length", out var text) ? int.Parse(text, CultureInfo.InvariantCulture) : 0;

    /// <summary>Gets a value indicating whether only the first byte is wanted, as when a file is opened.</summary>
    internal bool IsFirstByte => Headers.TryGetValue(RangeHeader, out var range) && range == "bytes=0-0";

    /// <summary>Gets a value of the query.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Decoded value, or null.</returns>
    internal string? Value(string name)
    {
        foreach (var part in Query.Split('&'))
        {
            if (part.StartsWith($"{name}=", StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(part[(name.Length + 1)..]);
            }
        }

        return null;
    }

    /// <summary>Gets the requested part of a file.</summary>
    /// <param name="length">Size of the file.</param>
    /// <returns>First byte and the byte after the last one, or null for the whole file.</returns>
    internal (int Start, int End)? Part(int length)
    {
        if (!Headers.TryGetValue(RangeHeader, out var range))
        {
            return null;
        }

        var ends = range[(range.IndexOf('=') + 1)..].Split('-');
        return (int.Parse(ends[0], CultureInfo.InvariantCulture), Math.Min(length, int.Parse(ends[1], CultureInfo.InvariantCulture) + 1));
    }
}
