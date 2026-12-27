// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Reads the file that describes a folder with an exported database. The folder can come from somebody else, so nothing in the file is trusted.</summary>
internal static class FolderManifest
{
    /// <summary>File in the folder.</summary>
    internal const string FileName = "manifest.json";

    /// <summary>Value that marks a folder of this kind.</summary>
    private const string Marker = "ReactiveDB export";

    /// <summary>Oldest supported export manifest.</summary>
    private const int FirstVersion = 1;

    /// <summary>Manifest version that supports schemas and quoted names.</summary>
    private const int LatestVersion = 3;

    /// <summary>Largest file that the database accepts.</summary>
    private const long MaximumLength = 16 * 1024 * 1024;

    /// <summary>Character that separates the schema from the name of a table in the files.</summary>
    private const char SchemaSeparator = '\u2040';

    /// <summary>Character for the names of tables that is no letter and no digit.</summary>
    private const char Underscore = '_';

    /// <summary>Formats of the rows.</summary>
    private static readonly string[] Formats = [DatabaseFolder.Json, DatabaseFolder.Csv, DatabaseFolder.Parquet];

    /// <summary>Reads the description of a folder, and checks that its files are there.</summary>
    /// <param name="path">Folder.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Contents.</returns>
    /// <exception cref="InputException">The folder does not hold an exported database, or a name in it leads to another place.</exception>
    internal static async Task<FolderContents> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var manifest = new FileInfo(Path.Combine(path, FileName));
        if (!manifest.Exists)
        {
            throw new InputException($"This folder does not hold an exported database, because it has no {FileName}.");
        }

        CheckLink(manifest);
        if (manifest.Length > MaximumLength)
        {
            throw Unknown();
        }

        try
        {
            await using var stream = manifest.OpenRead();
            using var document = await JsonDocument.ParseAsync(stream, default, cancellationToken).ConfigureAwait(false);
            return Read(document.RootElement, path);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // Damaged escapes in a text are only found when the text is read.
            throw new InputException($"{FileName} is damaged: {error.Message}", error);
        }
    }

    /// <summary>Reads the parsed description.</summary>
    /// <param name="root">Description.</param>
    /// <param name="path">Folder.</param>
    /// <returns>Contents.</returns>
    /// <exception cref="InputException">The description is not one of an exported database.</exception>
    private static FolderContents Read(in JsonElement root, string path)
    {
        var format = Format(root);
        if (!root.TryGetProperty("tables", out var entries) || entries.ValueKind is not JsonValueKind.Array)
        {
            throw Unknown();
        }

        List<string> tables = [];
        List<string> schemas = [];
        var bytes = 0L;
        foreach (var entry in entries.EnumerateArray())
        {
            var (name, file) = Table(entry, format);
            var separator = name.IndexOf(SchemaSeparator, StringComparison.Ordinal);
            if (separator > 0 && !schemas.Contains(name[..separator]))
            {
                schemas.Add(name[..separator]);
            }

            tables.Add(name.Replace(SchemaSeparator, '.'));
            var info = new FileInfo(Path.Combine(path, file));
            CheckLink(info);
            bytes += info.Exists ? info.Length : throw new InputException($"The file {file} is missing in this folder.");
        }

        return new(format, tables, schemas, bytes);
    }

    /// <summary>Reads the format of the rows, and checks that this application can read the folder.</summary>
    /// <param name="root">Description.</param>
    /// <returns>Format.</returns>
    /// <exception cref="InputException">The description is not one of an exported database, or another version wrote it.</exception>
    private static string Format(in JsonElement root)
    {
        if (Text(root, "format") != Marker)
        {
            throw Unknown();
        }

        if (!root.TryGetProperty("version", out var version) || version.ValueKind is not JsonValueKind.Number || !version.TryGetInt32(out var number) || number is < FirstVersion or > LatestVersion)
        {
            throw new InputException("Another version of the application wrote this folder, and it cannot be read here.");
        }

        return Text(root, "data") is { } format && Array.IndexOf(Formats, format) >= 0 ? format : throw Unknown();
    }

    /// <summary>Reads one table. Its file must have the name of the table, so that it cannot lie outside the folder.</summary>
    /// <param name="entry">Description of the table.</param>
    /// <param name="format">Format of the rows.</param>
    /// <returns>Name of the table and its file.</returns>
    /// <exception cref="InputException">A name is missing or not allowed.</exception>
    private static (string Name, string File) Table(in JsonElement entry, string format)
    {
        if (Text(entry, "name") is not { } name || Text(entry, "file") is not { } file)
        {
            throw Unknown();
        }

        if (!IsName(name))
        {
            throw Refused("table", name, "Names of tables have only letters, digits and underscores");
        }

        return file == $"{name}.{format}" ? (name, file) : throw Refused("file", file, $"The rows of {name.Replace(SchemaSeparator, '.')} must be in the file {name}.{format} of this folder");
    }

    /// <summary>Reads a text.</summary>
    /// <param name="parent">Object, or another value.</param>
    /// <param name="name">Name of the text.</param>
    /// <returns>The text, or null when there is none.</returns>
    private static string? Text(in JsonElement parent, string name) =>
        parent.ValueKind is JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    /// <summary>Checks the name of a table.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether an export writes such a name.</returns>
    private static bool IsName(string name)
    {
        foreach (var character in name)
        {
            if (!char.IsLetterOrDigit(character) && character is not (Underscore or SchemaSeparator))
            {
                return false;
            }
        }

        return name.Length != 0;
    }

    /// <summary>Refuses a link, which could lead to a file that the user did not mean.</summary>
    /// <param name="file">File in the folder.</param>
    /// <exception cref="InputException">The file is a link.</exception>
    private static void CheckLink(FileInfo file)
    {
        if (file.LinkTarget is not null)
        {
            throw new InputException($"{file.Name} in this folder is a link to another file. Links are not followed, so that no other file is read. Replace it with the file itself.");
        }
    }

    /// <summary>Describes a folder of another kind.</summary>
    /// <returns>The error.</returns>
    private static InputException Unknown() => new($"{FileName} does not describe an exported database.");

    /// <summary>Describes a name that is not allowed.</summary>
    /// <param name="kind">What has the name.</param>
    /// <param name="name">Name.</param>
    /// <param name="rule">What is allowed.</param>
    /// <returns>The error.</returns>
    private static InputException Refused(string kind, string name, string rule) =>
        new($"{FileName} names the {kind} '{CellText.Preview(name)}', which is not allowed. {rule}. Nothing was read.");
}
