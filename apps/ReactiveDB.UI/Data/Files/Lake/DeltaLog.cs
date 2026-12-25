// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>The history of a Delta Lake table as its log files describe it.</summary>
internal sealed class DeltaLog
{
    /// <summary>Name of the directory that holds the log.</summary>
    internal const string Folder = "_delta_log";

    /// <summary>Member with the type of a field.</summary>
    private const string TypeMember = "type";

    /// <summary>Longest line of the log that is examined.</summary>
    private const int MaximumLine = 64 * 1024 * 1024;

    /// <summary>Files of the last version that was read.</summary>
    private readonly Dictionary<string, DeltaFile> _files = [];

    /// <summary>Initializes a new instance of the <see cref="DeltaLog"/> class.</summary>
    private DeltaLog()
    {
    }

    /// <summary>Gets the versions, the oldest first.</summary>
    internal List<DeltaVersion> Versions { get; } = [];

    /// <summary>Gets the data files of the requested version.</summary>
    internal IReadOnlyCollection<DeltaFile> Files => _files.Values;

    /// <summary>Gets the fields of the table.</summary>
    internal List<SchemaField> Schema { get; } = [];

    /// <summary>Gets the names of the partition columns.</summary>
    internal List<string> PartitionColumns { get; } = [];

    /// <summary>Gets the settings of the table.</summary>
    internal List<(string Name, string Value)> Settings { get; } = [];

    /// <summary>Gets the table name in the metadata, or an empty string.</summary>
    internal string Name { get; private set; } = string.Empty;

    /// <summary>Gets the required reader and writer versions, or an empty string.</summary>
    internal string Protocol { get; private set; } = string.Empty;

    /// <summary>Finds the newest version of a table.</summary>
    /// <param name="directory">Table directory.</param>
    /// <returns>The version, or -1 when the log is empty.</returns>
    internal static long Newest(string directory)
    {
        long version = -1;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(directory, Folder), "*.json"))
        {
            version = Math.Max(version, Number(file));
        }

        return version;
    }

    /// <summary>Finds the newest version of a table whose history is complete.</summary>
    /// <param name="directory">Table directory.</param>
    /// <returns>The version.</returns>
    /// <exception cref="NotSupportedException">The log is empty, or does not start with the first version.</exception>
    internal static long Last(string directory)
    {
        var newest = Newest(directory);
        if (newest < 0)
        {
            throw new NotSupportedException("The log of this table is empty.");
        }

        return File.Exists(Commit(directory, 0))
            ? newest
            : throw new NotSupportedException("The oldest entries of the log of this table were removed. Only tables with their complete log can be read.");
    }

    /// <summary>Reads the log.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="version">Version whose files are wanted, or null for the newest one. Later versions are only listed.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The history.</returns>
    /// <exception cref="InvalidDataException">The log is damaged.</exception>
    /// <exception cref="NotSupportedException">The log is not complete.</exception>
    internal static async Task<DeltaLog> ReadAsync(string directory, long? version, CancellationToken cancellationToken)
    {
        var last = Last(directory);
        var files = new TableFiles(directory, string.Empty);
        var log = new DeltaLog();
        var current = Empty(0);
        try
        {
            await foreach (var action in DeltaLakeHistory.ReadActionsAsync(0, last, files.OpenAsync, MaximumLine, cancellationToken).ConfigureAwait(false))
            {
                if (action.Version != current.Number)
                {
                    log.Add(directory, current);
                    current = Empty(action.Version);
                }

                current = log.Apply(action, current, version is null || action.Version <= version);
            }
        }
        catch (Exception error) when (error is JsonException or FormatException)
        {
            throw new InvalidDataException("The log of the table is damaged.", error);
        }

        log.Add(directory, current);
        return log;
    }

    /// <summary>Finds the version that was current at a time.</summary>
    /// <param name="time">Time.</param>
    /// <returns>The version, or null when the table is newer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal DeltaVersion? At(DateTimeOffset time) => Versions.FindLast(version => version.Time <= time);

    /// <summary>Reads the version number of a log file.</summary>
    /// <param name="file">Path.</param>
    /// <returns>The number, or -1 for another file.</returns>
    private static long Number(string file) =>
        long.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : -1;

    /// <summary>Writes partition values the way directories name them.</summary>
    /// <param name="add">Added file.</param>
    /// <returns>Names and values, or an empty string.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Partition(JsonElement add) =>
        string.Join('/', JsonRead.Pairs(add, "partitionValues", "NULL").ConvertAll(static value => $"{value.Name}={value.Value}"));

    /// <summary>Reads the row count that a writer stored for a file.</summary>
    /// <param name="add">Added file.</param>
    /// <returns>The count, or null.</returns>
    private static long? Rows(JsonElement add)
    {
        var text = JsonRead.Text(add, "stats");
        if (text.Length == 0)
        {
            return null;
        }

        try
        {
            using var stats = JsonDocument.Parse(text);
            return JsonRead.Number(stats.RootElement, "numRecords");
        }
        catch (JsonException)
        {
            // Statistics are optional, so damaged ones only leave the count unknown.
            return null;
        }
    }

    /// <summary>Gets the log file of a version.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="version">Number.</param>
    /// <returns>Full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Commit(string directory, long version) => Path.Combine(directory, Folder, string.Create(CultureInfo.InvariantCulture, $"{version:D20}.json"));

    /// <summary>Creates a version before its actions are read.</summary>
    /// <param name="number">Number.</param>
    /// <returns>The version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DeltaVersion Empty(long number) => new(number, null, string.Empty, string.Empty, 0, 0);

    /// <summary>Keeps a complete version. Its time is the one of the log file when the writer left it out.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="version">Version.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Add(string directory, DeltaVersion version) =>
        Versions.Add(version with { Time = version.Time ?? new DateTimeOffset(File.GetLastWriteTimeUtc(Commit(directory, version.Number))) });

    /// <summary>Applies one action of the log.</summary>
    /// <param name="action">Action.</param>
    /// <param name="version">Version so far.</param>
    /// <param name="applies">Whether the files and the schema change.</param>
    /// <returns>The version with the information of the action.</returns>
    private DeltaVersion Apply(DeltaLakeAction action, DeltaVersion version, bool applies)
    {
        var value = action.Value;
        switch (action.Name)
        {
            case "add":
            {
                if (applies)
                {
                    var path = JsonRead.Text(value, "path");
                    _files[path] = new(path, Partition(value), JsonRead.Number(value, "size"), Rows(value), JsonRead.Time(value, "modificationTime"), version.Number);
                }

                return version with { Added = version.Added + 1 };
            }

            case "remove":
            {
                _ = applies && _files.Remove(JsonRead.Text(value, "path"));
                return version with { Removed = version.Removed + 1 };
            }

            case "commitInfo":
            {
                var details = string.Join(", ", JsonRead.Pairs(value, "operationParameters").ConvertAll(static pair => $"{pair.Name}: {pair.Value}"));
                return version with { Time = JsonRead.Time(value, "timestamp"), Operation = JsonRead.Text(value, "operation"), Details = details };
            }

            case "protocol" when applies:
            {
                Protocol = $"Reader {JsonRead.Text(value, "minReaderVersion")}, writer {JsonRead.Text(value, "minWriterVersion")}";
                break;
            }

            case "metaData" when applies:
            {
                Describe(value);
                break;
            }
        }

        return version;
    }

    /// <summary>Keeps the schema and the settings.</summary>
    /// <param name="metadata">Description of the table.</param>
    private void Describe(JsonElement metadata)
    {
        Name = JsonRead.Text(metadata, "name");
        Schema.Clear();
        PartitionColumns.Clear();
        PartitionColumns.AddRange(JsonRead.Texts(metadata, "partitionColumns"));
        Settings.Clear();
        Settings.AddRange(JsonRead.Pairs(metadata, "configuration"));
        if (JsonRead.Text(metadata, "schemaString") is not { Length: > 0 } text)
        {
            return;
        }

        using var schema = JsonDocument.Parse(text);
        AddFields(schema.RootElement, []);
    }

    /// <summary>Adds the fields of a type and the fields inside them.</summary>
    /// <param name="type">Record, list or map.</param>
    /// <param name="path">Names above it.</param>
    private void AddFields(JsonElement type, IReadOnlyList<string> path)
    {
        foreach (var field in JsonRead.Items(type, "fields"))
        {
            var note = path.Count == 0 && PartitionColumns.Contains(JsonRead.Text(field, "name")) ? "Partition column" : string.Empty;
            Add(field, TypeMember, JsonRead.Text(field, "name"), "nullable", note);
        }

        // Lists and maps describe their elements, keys and values.
        Add(type, "elementType", "element", "containsNull", string.Empty);
        Add(type, "keyType", "key", string.Empty, string.Empty);
        Add(type, "valueType", "value", "valueContainsNull", string.Empty);

        void Add(JsonElement field, string typeMember, string name, string nullableMember, string note)
        {
            if (JsonRead.Member(field, typeMember) is not { } nested)
            {
                return;
            }

            IReadOnlyList<string> own = [.. path, name];
            var isRequired = nullableMember.Length == 0 || JsonRead.Text(field, nullableMember) == "false";
            var typeName = nested.ValueKind is JsonValueKind.Object ? JsonRead.Text(nested, TypeMember) : JsonRead.Text(nested);
            Schema.Add(new(own, typeName, isRequired) { Note = note });
            if (nested.ValueKind is JsonValueKind.Object)
            {
                AddFields(nested, own);
            }
        }
    }
}
