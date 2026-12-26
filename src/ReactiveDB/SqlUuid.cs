// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>UUID version and timestamp operations.</summary>
internal static class SqlUuid
{
    /// <summary>Binds UUID scalar operations.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Bound operation or null.</returns>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "RANDOM")
        {
            return SqlRandom.Bind<T>(args.Count);
        }

        if (name is "UUID" or "UUIDV4" or "GEN_RANDOM_UUID" && args.Count == 0)
        {
            return SqlProjectionReader<T>.Bind(static _ => Guid.NewGuid(), "UUID");
        }

        if (name == "UUIDV7" && args.Count == 0)
        {
            return SqlProjectionReader<T>.Bind(static _ => Guid.CreateVersion7(), "UUID");
        }

        return name == "UUID_EXTRACT_TIMESTAMP" && args.Count == 1 ? SqlProjectionReader<T>.Bind(row => Timestamp(args[0](row)), "TIMESTAMPTZ") : null;
    }

    /// <summary>Reads the UUID version nibble.</summary>
    /// <param name="value">UUID value.</param>
    /// <returns>Version nibble.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object Version(object value) => Parse(value).Version;

    /// <summary>Reads the millisecond timestamp of a version seven UUID.</summary>
    /// <param name="value">UUID value.</param>
    /// <returns>UTC timestamp or null.</returns>
    /// <exception cref="FormatException">The identifier is malformed or is not version seven.</exception>
    internal static object? Timestamp(object? value)
    {
        if (value is null)
        {
            return null;
        }

        const int versionSeven = 7;
        const int timestampBytes = 6;
        var uuid = Parse(value);
        if (uuid.Version != versionSeven)
        {
            throw new FormatException($"Given UUID is with version {uuid.Version}, not version 7.");
        }

        Span<byte> bytes = stackalloc byte[16];
        _ = uuid.TryWriteBytes(bytes, bigEndian: true, out _);
        long milliseconds = 0;
        foreach (var item in bytes[..timestampBytes])
        {
            milliseconds = (milliseconds << 8) | item;
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    }

    /// <summary>Converts a SQL value to a UUID.</summary>
    /// <param name="value">UUID value.</param>
    /// <returns>Parsed identifier.</returns>
    private static Guid Parse(object value) => value is Guid uuid ? uuid : Guid.Parse(SqlMath.Text(value)!);
}
