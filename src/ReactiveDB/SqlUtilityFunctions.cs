// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Binds the general utility contracts for statistics, sort keys, delays, storage blocks and environment access.</summary>
internal static class SqlUtilityFunctions
{
    /// <summary>Longest delay accepted by one <c>sleep_ms</c> call.</summary>
    internal const long MaximumSleep = 60_000;

    /// <summary>String function result declaration.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Diagnostic for an inaccessible or malformed catalog argument.</summary>
    private const string InvalidBlockCatalog = "GET_BLOCK_SIZE requires the name of an attached, accessible database.";

    /// <summary>Arity of a two-argument function.</summary>
    private const int Pair = 2;

    /// <summary>Declared result of <c>stats</c>.</summary>
    private const string StatisticsType = "STRUCT(type VARCHAR, min VARCHAR, max VARCHAR, has_null BOOLEAN, has_no_null BOOLEAN)";

    /// <summary>Binds a utility function.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Reader, or null for another function.</returns>
    /// <exception cref="FormatException">Wrong arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is "TIMEZONE_VERSION" or "VERSION")
        {
            return Version<T>(name, args.Count);
        }

        var arity = name switch
        {
            "STATS" or "SLEEP_MS" or "GET_BLOCK_SIZE" or "GETENV" => 1,
            "ICU_SORT_KEY" => Pair,
            _ => 0,
        };
        if (arity == 0)
        {
            return null;
        }

        if (args.Count != arity)
        {
            throw new FormatException($"{name} requires {arity} argument(s).");
        }

        return name switch
        {
            "STATS" => Statistics(args[0]),
            "ICU_SORT_KEY" => SqlDeclaredReader<T>.Bind(row => SortKey(args[0](row), args[1](row)), "BLOB"),
            "SLEEP_MS" => SqlDeclaredReader<T>.Bind(row => Sleep(args[0](row)), "NULL"),
            "GET_BLOCK_SIZE" => SqlDeclaredReader<T>.Bind(row => BlockSize(args[0](row)), "BIGINT"),
            _ => SqlDeclaredReader<T>.Bind(row => SqlShellEnvironment.Read(args[0](row)), TextType),
        };
    }

    /// <summary>Binds a version from the engine or the pinned timezone catalog.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Requested version.</param>
    /// <param name="arity">Number of supplied arguments.</param>
    /// <returns>A declared VARCHAR reader for the timezone release.</returns>
    /// <exception cref="FormatException">An argument was supplied.</exception>
    private static Func<T, object?> Version<T>(string name, int arity)
    {
        if (arity != 0)
        {
            throw new FormatException($"{name} requires no arguments.");
        }

        var identity = name == "VERSION" ? SqlInformation.BuildVersion().Version : SqlZoneRules.Version;
        return SqlDeclaredReader<T>.Bind(_ => identity, TextType);
    }

    /// <summary>Describes what binding knows about an expression; fields that require data are null.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="argument">Bound expression, which is not evaluated unless it is a literal.</param>
    /// <returns>Constant statistics reader.</returns>
    private static Func<T, object?> Statistics<T>(Func<T, object?> argument)
    {
        var literal = argument.Target as SqlLiteralReader<T>;
        var value = literal?.Value;
        var known = literal is not null;
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["type"] = SqlTypeInspection.Declaration(argument),
            ["min"] = value is null ? null : SqlMath.Text(value),
            ["max"] = value is null ? null : SqlMath.Text(value),
            ["has_null"] = known ? value is null : null,
            ["has_no_null"] = known ? value is not null : null,
        };
        var result = new SqlStructValue(fields);
        return SqlDeclaredReader<T>.Bind(_ => result, StatisticsType);
    }

    /// <summary>Encodes a managed collation key.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="collation">Managed collation name such as <c>binary</c>, <c>nocase</c> or <c>nocase.noaccent</c>.</param>
    /// <returns>Versioned binary key, or SQL null.</returns>
    /// <exception cref="FormatException">Non-text input or unsupported collation.</exception>
    private static byte[]? SortKey(object? text, object? collation)
    {
        if (text is null || collation is null)
        {
            return null;
        }

        return text is string value && collation is string name
            ? SqlCollation.Parse(name).SortKey(value)
            : throw new FormatException("ICU_SORT_KEY requires text and a collation name.");
    }

    /// <summary>Waits without blocking past query cancellation.</summary>
    /// <param name="milliseconds">Delay.</param>
    /// <returns>SQL null.</returns>
    /// <exception cref="FormatException">Negative, oversized or non-integral delay.</exception>
    private static object? Sleep(object? milliseconds)
    {
        if (milliseconds is null)
        {
            return null;
        }

        var delay = Delay(milliseconds);
        var token = SqlQueryScope.Active?.Token ?? CancellationToken.None;
        _ = token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(delay));
        token.ThrowIfCancellationRequested();
        return null;
    }

    /// <summary>Validates a bounded nonnegative integral delay.</summary>
    /// <param name="milliseconds">Requested delay.</param>
    /// <returns>Delay in milliseconds.</returns>
    /// <exception cref="FormatException">Negative, oversized or non-integral delay.</exception>
    private static long Delay(object milliseconds)
    {
        var delay = milliseconds is long or int or short or sbyte or byte ? Convert.ToInt64(milliseconds, CultureInfo.InvariantCulture) : -1;
        return delay is < 0 or > MaximumSleep
            ? throw new FormatException($"SLEEP_MS requires an integer from 0 to {MaximumSleep} milliseconds.")
            : delay;
    }

    /// <summary>Reports the fixed block size of the current database's checkpoint file.</summary>
    /// <param name="database">Catalog name.</param>
    /// <returns>Bytes per block, or SQL null when the storage has no fixed blocks.</returns>
    /// <exception cref="FormatException">Unknown catalog or no query scope.</exception>
    private static long? BlockSize(object? database)
    {
        if (database is null)
        {
            return null;
        }

        if (database is not string name)
        {
            throw new FormatException(InvalidBlockCatalog);
        }

        var scope = SqlQueryScope.Active is { Mutation: false } query ? query : throw new FormatException("GET_BLOCK_SIZE is available only in a query.");
        string? storage;
        if (scope.Route is { } route)
        {
            var snapshot = route.ExplicitSnapshot(name) ?? throw new FormatException(InvalidBlockCatalog);
            storage = snapshot.Extensions?.Storage;
        }
        else if (name.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            storage = scope.Storage;
        }
        else
        {
            throw new FormatException(InvalidBlockCatalog);
        }

        return storage is { } path ? StorageBlockSize(path) : null;
    }

    /// <summary>Reads the checkpoint signature to find its page size.</summary>
    /// <param name="path">Database file path.</param>
    /// <returns>Page size, or null for a JSON checkpoint or a database that has not been written yet.</returns>
    private static long? StorageBlockSize(string path)
    {
        const int signatureLength = 8;
        Span<byte> signature = stackalloc byte[signatureLength];
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            _ = stream.ReadAtLeast(signature, signatureLength, throwOnEndOfStream: false);
        }
        catch (FileNotFoundException)
        {
            return null;
        }

        if (CheckpointPageFile.IsFormat3(signature))
        {
            return (long)CheckpointPageFile.PageSize;
        }

        return CheckpointPages.IsPaged(signature) ? (long)CheckpointPages.PageSize : null;
    }
}
