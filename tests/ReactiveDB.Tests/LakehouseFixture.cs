// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Holds the files of one lakehouse table in memory, so that tests can read or damage them.</summary>
internal sealed class LakehouseFixture
{
    /// <summary>Gets the table files by relative path.</summary>
    internal Dictionary<string, byte[]> Files { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Loads one independent table archive.</summary>
    /// <param name="folder">Fixture folder.</param>
    /// <param name="name">Archive name without extension.</param>
    /// <returns>The table files.</returns>
    internal static async Task<LakehouseFixture> OpenAsync(string folder, string name)
    {
        var result = new LakehouseFixture();
        await using var archive = await ZipFile.OpenReadAsync(Locate(folder, $"{name}.zip"));
        foreach (var entry in archive.Entries)
        {
            await using var source = await entry.OpenAsync();
            await using var content = new MemoryStream();
            await source.CopyToAsync(content);
            result.Files.Add(entry.FullName, content.ToArray());
        }

        return result;
    }

    /// <summary>Reads the expected result of one fixture.</summary>
    /// <param name="folder">Fixture folder.</param>
    /// <param name="name">File name.</param>
    /// <returns>Text with line feeds.</returns>
    internal static async Task<string> ReadTextAsync(string folder, string name) => (await File.ReadAllTextAsync(Locate(folder, name))).ReplaceLineEndings("\n");

    /// <summary>Encodes logical records as one Parquet file.</summary>
    /// <param name="fields">Physical fields.</param>
    /// <param name="rows">Logical records.</param>
    /// <returns>The file bytes.</returns>
    internal static async Task<byte[]> ParquetAsync(ParquetField[] fields, params IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Reads all records as sorted canonical text.</summary>
    /// <param name="rows">Records to read.</param>
    /// <returns>Sorted text.</returns>
    internal static async Task<string[]> DescribeAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        var lines = new List<string>();
        await foreach (var row in rows)
        {
            lines.Add(Describe(row));
        }

        lines.Sort(StringComparer.Ordinal);
        return [.. lines];
    }

    /// <summary>Renders one value with its structure and without its CLR container type.</summary>
    /// <param name="value">Value to render.</param>
    /// <returns>Canonical text.</returns>
    internal static string Describe(object? value) => value switch
    {
        null => "null",
        string text => $"'{text}'",
        byte[] bytes => $"x{Convert.ToHexString(bytes)}",
        bool flag => flag ? "true" : "false",
        IReadOnlyDictionary<string, object?> record => $"{{{Join(record, static pair => $"{pair.Key}:{Describe(pair.Value)}")}}}",
        IReadOnlyList<KeyValuePair<object, object?>> map => $"<{Join(map, static pair => $"{Describe(pair.Key)}={Describe(pair.Value)}")}>",
        IReadOnlyList<object?> list => $"[{Join(list, Describe)}]",
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("O", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
        NanosecondTimestamp exact => $"{exact.NanosecondsSinceUnixEpoch}ns",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };

    /// <summary>Opens one table file by its URI-encoded log path.</summary>
    /// <param name="path">Log path.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The content.</returns>
    /// <exception cref="FileNotFoundException">The table has no such file.</exception>
    internal ValueTask<Stream> Resolve(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Files.TryGetValue(Uri.UnescapeDataString(path), out var bytes)
            ? ValueTask.FromResult<Stream>(new MemoryStream(bytes, false))
            : throw new FileNotFoundException("The fixture has no such file.", path);
    }

    /// <summary>Opens one table file by the end of the location that its writer recorded.</summary>
    /// <param name="path">Recorded location.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The content.</returns>
    internal ValueTask<Stream> ResolveMoved(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var directory = path.LastIndexOf("/data/", StringComparison.Ordinal);
        var key = path[(Math.Max(directory, path.LastIndexOf("/metadata/", StringComparison.Ordinal)) + 1)..];
        return ValueTask.FromResult<Stream>(new MemoryStream(Files[key], false));
    }

    /// <summary>Lists the file names directly inside one directory.</summary>
    /// <param name="directory">Directory path.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>File names.</returns>
    internal IAsyncEnumerable<string> List(string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var names = new List<string>();
        foreach (var path in Files.Keys)
        {
            if (path.StartsWith($"{directory}/", StringComparison.Ordinal) && path.LastIndexOf('/') == directory.Length)
            {
                names.Add(path[(directory.Length + 1)..]);
            }
        }

        return names.ToAsyncEnumerable();
    }

    /// <summary>Stores UTF-8 text as one table file.</summary>
    /// <param name="path">Relative path.</param>
    /// <param name="text">Content.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Write(string path, string text) => Files[path] = Encoding.UTF8.GetBytes(text);

    /// <summary>Replaces text inside one UTF-8 table file.</summary>
    /// <param name="path">Relative path.</param>
    /// <param name="old">Text that must be present.</param>
    /// <param name="replacement">New text.</param>
    /// <exception cref="ArgumentException">The file does not contain the text.</exception>
    internal void Replace(string path, string old, string replacement)
    {
        var text = Encoding.UTF8.GetString(Files[path]);
        if (!text.Contains(old, StringComparison.Ordinal))
        {
            throw new ArgumentException("The fixture does not contain the text.", nameof(old));
        }

        Write(path, text.Replace(old, replacement, StringComparison.Ordinal));
    }

    /// <summary>Finds the first path that ends with a suffix.</summary>
    /// <param name="suffix">Path suffix.</param>
    /// <returns>The path.</returns>
    /// <exception cref="ArgumentException">No path has the suffix.</exception>
    internal string Find(string suffix)
    {
        foreach (var path in Files.Keys)
        {
            if (path.EndsWith(suffix, StringComparison.Ordinal))
            {
                return path;
            }
        }

        throw new ArgumentException("The fixture does not contain the file.", nameof(suffix));
    }

    /// <summary>Writes the table files below a directory.</summary>
    /// <param name="directory">Target directory.</param>
    /// <returns>Completion.</returns>
    internal async Task ExtractAsync(string directory)
    {
        foreach (var file in Files)
        {
            var path = Path.Combine(directory, file.Key);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, file.Value);
        }
    }

    /// <summary>Finds one fixture file in the repository.</summary>
    /// <param name="folder">Fixture folder.</param>
    /// <param name="name">File name.</param>
    /// <returns>The full path.</returns>
    private static string Locate(string folder, string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "ReactiveDB.slnx")))
        {
            directory = directory.Parent!;
        }

        return Path.Combine(directory.FullName, "tests", "ReactiveDB.Tests", "Fixtures", folder, name);
    }

    /// <summary>Joins rendered elements.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="items">Elements.</param>
    /// <param name="render">Renders one element.</param>
    /// <returns>Joined text.</returns>
    private static string Join<T>(IEnumerable<T> items, Func<T, string> render)
    {
        var parts = new List<string>();
        foreach (var item in items)
        {
            parts.Add(render(item));
        }

        return string.Join(',', parts);
    }
}
