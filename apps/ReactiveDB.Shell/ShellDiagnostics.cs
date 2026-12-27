// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Shell;

/// <summary>Writes a support bundle from fixed fields. It has no statement text, object name, path or stored value.</summary>
internal static class ShellDiagnostics
{
    /// <summary>Bundle format version.</summary>
    private const int Version = 1;

    /// <summary>Settings that hold one of a fixed list of words. Other text settings can hold names or paths.</summary>
    private static readonly FrozenSet<string> WordSettings =
        FrozenSet.ToFrozenSet(["arithmetic_profile", "logging_component", "logging_level", "logging_storage"], StringComparer.Ordinal);

    /// <summary>Counted catalog relations and their labels.</summary>
    private static readonly (string Label, string Source)[] Objects =
    [
        ("tables", "information_schema.tables WHERE table_type <> 'VIEW'"),
        ("views", "information_schema.views"),
        ("columns", "information_schema.columns"),
        ("constraints", "information_schema.table_constraints"),
        ("indexes", "reactivedb_indexes() WHERE index_name IS NOT NULL"),
    ];

    /// <summary>Engine build fields.</summary>
    private static readonly string[] BuildFields = ["library_version", "source_id", "platform"];

    /// <summary>Storage counters. The database name is not one of them.</summary>
    private static readonly string[] StorageFields =
        ["format", "checkpoint_bytes", "block_size", "total_blocks", "wal_bytes", "memory_bytes", "table_count", "row_count"];

    /// <summary>Log event fields.</summary>
    private static readonly string[] EventFields =
    [
        "timestamp", "severity", "component", "message", "query_id", "session_id", "context_id", "row_count", "elapsed_ticks", "allocated_bytes",
        "peak_buffered_bytes", "spill_bytes",
    ];

    /// <summary>Log counters.</summary>
    private static readonly string[] StatusFields = ["session_id", "capacity", "retained_events", "dropped_events", "sink_failures"];

    /// <summary>Writes the bundle to a new file.</summary>
    /// <param name="snapshot">Current database state.</param>
    /// <param name="path">Destination. An existing file is not replaced.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="IOException">The destination exists or cannot be written.</exception>
    internal static async Task WriteAsync(DatabaseSnapshot snapshot, string path, CancellationToken token)
    {
        // Read the log first, because the queries below can add events to it.
        var events = await ReadAsync(snapshot, "SELECT * FROM reactivedb_logs()", token).ConfigureAwait(false);
        var status = await ReadAsync(snapshot, "SELECT * FROM reactivedb_log_status()", token).ConfigureAwait(false);
        var settings = await ReadAsync(snapshot, "SELECT * FROM reactivedb_settings()", token).ConfigureAwait(false);
        var storage = await ReadAsync(snapshot, "SELECT * FROM pragma_metadata_info()", token).ConfigureAwait(false);
        var build = await ReadAsync(snapshot, "SELECT * FROM pragma_version()", token).ConfigureAwait(false);
        var counts = new List<(string Label, object? Count)>(Objects.Length);
        foreach (var (label, source) in Objects)
        {
            var count = await ReadAsync(snapshot, $"SELECT count(*) AS total FROM {source}", token).ConfigureAwait(false);
            counts.Add((label, count[0]["total"]));
        }

        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("format", "ReactiveDB diagnostics");
        writer.WriteNumber("version", Version);
        writer.WriteString("created", TimeProvider.System.GetUtcNow().UtcDateTime);
        WriteRows(writer, "engine", build, BuildFields);
        WriteRuntime(writer);
        writer.WriteStartObject("objects");
        counts.ForEach(count => WriteValue(writer, count.Label, count.Count));
        writer.WriteEndObject();
        WriteRows(writer, "storage", storage, StorageFields);
        WriteSettings(writer, settings);
        WriteRows(writer, "log", status, StatusFields);
        WriteRows(writer, "events", events, EventFields);
        writer.WriteEndObject();
        await writer.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>Reads one catalog relation.</summary>
    /// <param name="snapshot">Current database state.</param>
    /// <param name="sql">Fixed query.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>All rows.</returns>
    private static async Task<List<Row>> ReadAsync(DatabaseSnapshot snapshot, string sql, CancellationToken token)
    {
        var rows = new List<Row>();
        await foreach (var row in snapshot.QuerySql(sql, token).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Describes the runtime and its host without a machine or user name.</summary>
    /// <param name="writer">Bundle writer.</param>
    private static void WriteRuntime(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("runtime");
        writer.WriteString("framework", RuntimeInformation.FrameworkDescription);
        writer.WriteString("identifier", RuntimeInformation.RuntimeIdentifier);
        writer.WriteString("system", Environment.OSVersion.VersionString);
        writer.WriteNumber("processors", Environment.ProcessorCount);
        writer.WriteBoolean("dynamic_code", System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported);
        writer.WriteNumber("managed_bytes", GC.GetTotalMemory(false));
        writer.WriteEndObject();
    }

    /// <summary>Writes the settings. A setting that can hold a name or a path only reports whether it changed.</summary>
    /// <param name="writer">Bundle writer.</param>
    /// <param name="settings">Setting rows.</param>
    private static void WriteSettings(Utf8JsonWriter writer, List<Row> settings)
    {
        writer.WriteStartArray("settings");
        foreach (var setting in settings)
        {
            var name = (string)setting["name"]!;
            var value = setting["value"];
            writer.WriteStartObject();
            writer.WriteString("name", name);
            writer.WriteBoolean("changed", !Equals(value, setting["default_value"]));
            if (value is not string || WordSettings.Contains(name))
            {
                WriteValue(writer, nameof(value), value);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes the listed fields of each row and ignores all others.</summary>
    /// <param name="writer">Bundle writer.</param>
    /// <param name="label">Section label.</param>
    /// <param name="rows">Source rows.</param>
    /// <param name="fields">Permitted fields.</param>
    private static void WriteRows(Utf8JsonWriter writer, string label, List<Row> rows, string[] fields)
    {
        writer.WriteStartArray(label);
        foreach (var row in rows)
        {
            writer.WriteStartObject();
            foreach (var field in fields)
            {
                WriteValue(writer, field, row[field]);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes a time, a number, a switch or a fixed word in an invariant form.</summary>
    /// <param name="writer">Bundle writer.</param>
    /// <param name="name">Field label.</param>
    /// <param name="value">Field value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void WriteValue(Utf8JsonWriter writer, string name, object? value) =>
        writer.WriteString(name, value is DateTime time ? time.ToString("O", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture));
}
