// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Describes a logical database export: schema statements, data files and sequence positions.</summary>
internal sealed class SqlExportPlan
{
    /// <summary>Name of the completion manifest, written last.</summary>
    internal const string ManifestName = "manifest.json";

    /// <summary>Manifest format marker.</summary>
    private const string Marker = "ReactiveDB export";

    /// <summary>Manifest version property name.</summary>
    private const string VersionProperty = "version";

    /// <summary>Supported manifest version.</summary>
    private const long Version = 1;

    /// <summary>Manifest version that supports named type declarations.</summary>
    private const long NamedTypeVersion = 2;

    /// <summary>Manifest version for exports with schemas or quoted names.</summary>
    private const long QuotedNameVersion = 3;

    /// <summary>Manifest version carrying the persistent security catalog.</summary>
    private const long SecurityVersion = 4;

    /// <summary>Largest manifest accepted by IMPORT DATABASE.</summary>
    private const long MaxManifestBytes = 16 * 1024 * 1024;

    /// <summary>Schema statements that an imported manifest may contain.</summary>
    private static readonly Regex Definition = new(
        @"\A\s*CREATE\s+(?:UNIQUE\s+INDEX|INDEX|TABLE|VIEW|SEQUENCE|TYPE|SCHEMA)\s",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Simple identifiers.</summary>
    private static readonly Regex Identifier = new(@"\A\w+\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Word tokens used to find view dependencies.</summary>
    private static readonly Regex Word = new(@"\w+", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Strict UTF-8 without a byte order mark.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Gets the data file format.</summary>
    internal SqlTransferFormat Format { get; private init; }

    /// <summary>Gets the exported roles, memberships and privileges.</summary>
    internal SqlSecurityCatalog Security { get; private init; } = SqlSecurityCatalog.Empty;

    /// <summary>Gets the schema statements in dependency order.</summary>
    internal List<string> Schema { get; } = [];

    /// <summary>Gets the tables to load, parents before children.</summary>
    internal List<string> Tables { get; } = [];

    /// <summary>Gets the last generated value of each used sequence.</summary>
    internal List<(string Name, long Current)> Sequences { get; } = [];

    /// <summary>Gets or sets the manifest version, preserving legacy exports without named types.</summary>
    private long ManifestVersion { get; set; } = Version;

    /// <summary>Plans an export of every persistent SQL object.</summary>
    /// <param name="catalog">Tables and views.</param>
    /// <param name="relations">Foreign keys.</param>
    /// <param name="sequences">Sequences.</param>
    /// <param name="definitions">Schemas and named declarations.</param>
    /// <param name="queryNames">Binds a view definition and returns its natural column names.</param>
    /// <param name="format">Data file format.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="NotSupportedException">The catalog contains a host-registered typed table.</exception>
    internal static SqlExportPlan Create(
        IReadOnlyDictionary<string, ITableState> catalog,
        ImmutableArray<SqlRelation> relations,
        ImmutableDictionary<string, SqlSequence> sequences,
        SqlDefinitions definitions,
        Func<string, string[]> queryNames,
        SqlTransferFormat format)
    {
        var types = definitions.Types;
        var plan = new SqlExportPlan { Format = format, ManifestVersion = types.IsEmpty ? Version : NamedTypeVersion, Security = definitions.Security };
        plan.AddSchemas(definitions.Schemas);
        var pendingTypes = new List<string>(types.Keys);
        pendingTypes.Sort(StringComparer.OrdinalIgnoreCase);
        while (pendingTypes.Count != 0)
        {
            var name = pendingTypes.Find(candidate => !DependsOnType(types[candidate].Dependencies, pendingTypes))!;
            _ = pendingTypes.Remove(name);
            plan.Schema.Add($"CREATE TYPE {name} AS {types[name].Definition}");
        }

        var names = new List<string>(sequences.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            plan.AddSequence(name, sequences[name]);
        }

        var tables = new List<string>();
        var views = new List<string>();
        names = [.. catalog.Keys];
        names.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var entry = catalog[name];
            var group = entry switch
            {
                SqlTable => tables,
                SqlView => views,
                _ => throw new NotSupportedException($"EXPORT DATABASE supports SQL tables and views only; '{SqlSchemaNames.Display(name)}' is a host-registered table."),
            };
            group.Add(name);
        }

        while (tables.Count != 0)
        {
            var name = tables.Find(child => !DependsOnTable(child, relations, tables))!;
            _ = tables.Remove(name);
            plan.AddTable(name, (SqlTable)catalog[name]);
        }

        while (views.Count != 0)
        {
            var name = views.Find(view => !DependsOnView(view, ((SqlView)catalog[view]).Definition, views))!;
            _ = views.Remove(name);
            plan.AddView(name, (SqlView)catalog[name], queryNames);
        }

        plan.QuoteNames();
        if (!plan.Security.IsEmpty)
        {
            plan.ManifestVersion = SecurityVersion;
        }

        return plan;
    }

    /// <summary>Reads and validates a manifest before any catalog change.</summary>
    /// <param name="path">Manifest path.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="FileNotFoundException">The manifest is missing.</exception>
    /// <exception cref="InvalidDataException">The manifest is malformed, too large, from another version or contains a disallowed statement.</exception>
    internal static SqlExportPlan Read(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException("The export manifest is missing.");
        }

        if (info.Length > MaxManifestBytes)
        {
            throw Invalid();
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            return Parse(document.RootElement);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentNullException)
        {
            throw new InvalidDataException("The export manifest is malformed.", error);
        }
    }

    /// <summary>Writes the schema script, load script and, last, the completion manifest.</summary>
    /// <param name="directory">Staging directory.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Completion.</returns>
    internal async ValueTask WriteAsync(string directory, CancellationToken token)
    {
        var extension = SqlTransferOptions.Extension(Format);
        var format = Format.ToString().ToUpperInvariant();
        var schema = new StringBuilder();
        foreach (var statement in Schema)
        {
            _ = schema.Append(statement).Append(";\n");
        }

        var load = new StringBuilder();
        foreach (var table in Tables)
        {
            _ = load.Append(CultureInfo.InvariantCulture, $"COPY {SqlQuotedNames.Restore(table, schemas: true)} FROM '{table}{extension}' (FORMAT {format});\n");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "schema.sql"), schema.ToString(), Utf8, token).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(directory, "load.sql"), load.ToString(), Utf8, token).ConfigureAwait(false);
        await using var stream = new FileStream(Path.Combine(directory, ManifestName), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("format", Marker);
        writer.WriteNumber(VersionProperty, ManifestVersion);
        writer.WriteString("data", Format.ToString().ToLowerInvariant());
        writer.WriteStartArray("schema");
        Schema.ForEach(writer.WriteStringValue);
        writer.WriteEndArray();
        writer.WriteStartArray("tables");
        foreach (var table in Tables)
        {
            writer.WriteStartObject();
            writer.WriteString("name", table);
            writer.WriteString("file", $"{table}{extension}");
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("sequences");
        foreach (var (name, current) in Sequences)
        {
            writer.WriteStartObject();
            writer.WriteString("name", name);
            writer.WriteNumber("current", current);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (!Security.IsEmpty)
        {
            writer.WritePropertyName("security");
            Security.Write(writer);
        }

        writer.WriteEndObject();
        await writer.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>Creates the manifest validation error.</summary>
    /// <returns>The exception.</returns>
    private static InvalidDataException Invalid() => new("The export manifest is not a supported ReactiveDB export.");

    /// <summary>Validates manifest content.</summary>
    /// <param name="root">Manifest document.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="InvalidDataException">The manifest is from another version or contains a disallowed value.</exception>
    private static SqlExportPlan Parse(JsonElement root)
    {
        if (root.GetProperty("format").GetString() != Marker || root.GetProperty(VersionProperty).GetInt64() is not (>= Version and <= SecurityVersion))
        {
            throw Invalid();
        }

        var version = root.GetProperty(VersionProperty).GetInt64();
        var security = root.TryGetProperty("security", out var value);
        if (security != (version == SecurityVersion))
        {
            throw Invalid();
        }

        var plan = new SqlExportPlan
        {
            Format = SqlTransferOptions.ParseFormat(root.GetProperty("data").GetString()!),
            ManifestVersion = version,
            Security = security ? SqlSecurityCatalog.Read(value) : SqlSecurityCatalog.Empty,
        };
        foreach (var item in root.GetProperty("schema").EnumerateArray())
        {
            plan.Schema.Add(Require(Definition, item.GetString()!));
        }

        var extension = SqlTransferOptions.Extension(plan.Format);
        foreach (var item in root.GetProperty("tables").EnumerateArray())
        {
            var name = Require(Identifier, item.GetProperty("name").GetString()!);
            plan.Tables.Add(item.GetProperty("file").GetString() == name + extension ? name : throw Invalid());
        }

        foreach (var item in root.GetProperty("sequences").EnumerateArray())
        {
            plan.Sequences.Add((Require(Identifier, item.GetProperty("name").GetString()!), item.GetProperty("current").GetInt64()));
        }

        return plan;
    }

    /// <summary>Requires a manifest value to match a pattern.</summary>
    /// <param name="pattern">Allowed shape.</param>
    /// <param name="value">Manifest value.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The value does not match.</exception>
    private static string Require(Regex pattern, string value) => pattern.IsMatch(value) ? value : throw Invalid();

    /// <summary>Checks whether a named type depends on an unplanned type.</summary>
    /// <param name="dependencies">Named type dependencies.</param>
    /// <param name="pending">Unplanned types.</param>
    /// <returns>Whether a dependency is still pending.</returns>
    private static bool DependsOnType(string[] dependencies, List<string> pending)
    {
        foreach (var dependency in dependencies)
        {
            foreach (var name in pending)
            {
                if (name.Equals(dependency, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Checks whether a table references another table that is not yet planned.</summary>
    /// <param name="child">Candidate table.</param>
    /// <param name="relations">Foreign keys.</param>
    /// <param name="pending">Unplanned tables.</param>
    /// <returns>Whether the candidate must wait.</returns>
    private static bool DependsOnTable(string child, ImmutableArray<SqlRelation> relations, List<string> pending)
    {
        foreach (var relation in relations)
        {
            if (relation.Child.Equals(child, StringComparison.OrdinalIgnoreCase)
                && !relation.Parent.Equals(child, StringComparison.OrdinalIgnoreCase)
                && pending.Exists(name => name.Equals(relation.Parent, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether a view definition names another view that is not yet planned.</summary>
    /// <param name="view">Candidate view.</param>
    /// <param name="definition">View query.</param>
    /// <param name="pending">Unplanned views.</param>
    /// <returns>Whether the candidate must wait.</returns>
    private static bool DependsOnView(string view, string definition, List<string> pending)
    {
        foreach (var token in Word.EnumerateMatches(definition))
        {
            var word = definition.Substring(token.Index, token.Length);
            if (!word.Equals(view, StringComparison.OrdinalIgnoreCase) && pending.Exists(name => name.Equals(word, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Formats canonical index terms in key order.</summary>
    /// <param name="index">Index projection.</param>
    /// <param name="columns">Table columns.</param>
    /// <returns>Comma-separated index terms.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string IndexColumns(SqlUniqueIndex index, SqlColumn[] columns) => string.Join(", ", index.Fields(columns));

    /// <summary>Adds the user schemas before the objects that they own.</summary>
    /// <param name="schemas">Schema names.</param>
    private void AddSchemas(ImmutableHashSet<string> schemas)
    {
        var names = new List<string>(schemas);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            ManifestVersion = QuotedNameVersion;
            Schema.Add($"CREATE SCHEMA IF NOT EXISTS {name}");
        }
    }

    /// <summary>Writes quoted and schema-qualified names as SQL and marks the manifest when it has any.</summary>
    private void QuoteNames()
    {
        for (var index = 0; index < Schema.Count; index++)
        {
            var statement = SqlQuotedNames.Restore(Schema[index], schemas: true);
            if (statement == Schema[index])
            {
                continue;
            }

            ManifestVersion = QuotedNameVersion;
            Schema[index] = statement;
        }
    }

    /// <summary>Adds a sequence definition and its last generated value.</summary>
    /// <param name="name">Sequence name.</param>
    /// <param name="sequence">Sequence state.</param>
    private void AddSequence(string name, in SqlSequence sequence)
    {
        var cycle = sequence.Cycle ? " CYCLE" : string.Empty;
        Schema.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"CREATE SEQUENCE {name} START WITH {sequence.Start} INCREMENT BY {sequence.Step} MINVALUE {sequence.Minimum} MAXVALUE {sequence.Maximum}{cycle}"));
        if (sequence.Current is { } current)
        {
            Sequences.Add((name, current));
        }
    }

    /// <summary>Adds a table definition and its standalone indexes.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="table">SQL table.</param>
    private void AddTable(string name, SqlTable table)
    {
        Tables.Add(name);
        Schema.Add($"CREATE TABLE {name} ({table.Layout.Declaration})");
        var columns = table.Layout.Columns;
        for (var position = table.Layout.EmptyIndexes.Length; position < table.Indexes.Length; position++)
        {
            var index = table.Indexes[position];
            Schema.Add($"CREATE UNIQUE INDEX {index.Name} ON {name} ({IndexColumns(index, columns)}){index.Guard?.Clause}");
        }

        foreach (var lookup in table.Lookups)
        {
            Schema.Add($"CREATE INDEX {lookup.Projection.Name} ON {name} ({IndexColumns(lookup.Projection, columns)}){lookup.Projection.Guard?.Clause}");
        }

        foreach (var method in table.Methods)
        {
            Schema.Add(method.Definition.Statement(method.Definition.Name, name, method.Definition.Expression));
        }
    }

    /// <summary>Adds a view, keeping explicit column labels.</summary>
    /// <param name="name">View name.</param>
    /// <param name="view">View definition.</param>
    /// <param name="queryNames">Binds a definition and returns its natural column names.</param>
    private void AddView(string name, SqlView view, Func<string, string[]> queryNames)
    {
        string[] columns = [.. ((ITableState)view).ColumnNames];
        var natural = queryNames(view.Definition);
        var labels = natural.AsSpan().SequenceEqual(columns) ? string.Empty : $" ({string.Join(", ", columns)})";
        Schema.Add($"CREATE VIEW {name}{labels} AS {view.Definition}");
    }
}
