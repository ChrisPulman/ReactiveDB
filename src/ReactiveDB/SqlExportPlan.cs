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

    /// <summary>Manifest version for exports with macros, full-text indexes or foreign keys that form a cycle.</summary>
    private const long CatalogVersion = 5;

    /// <summary>Property with the schema statements, and the capture of a schema name.</summary>
    private const string SchemaProperty = "schema";

    /// <summary>Property with the statements that run after the rows are loaded.</summary>
    private const string ConstraintsProperty = "constraints";

    /// <summary>Largest manifest accepted by IMPORT DATABASE.</summary>
    private const long MaxManifestBytes = 16 * 1024 * 1024;

    /// <summary>Largest UTF-8 length of a data file name that is taken from its table.</summary>
    private const int MaxFileNameBytes = 200;

    /// <summary>Schema statements that an imported manifest may contain.</summary>
    private static readonly Regex Definition = new(
        @"\A\s*CREATE\s+(?:UNIQUE\s+INDEX|INDEX|TABLE|VIEW|SEQUENCE|TYPE|SCHEMA)\s",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Schema statements that only the newest manifest version may contain.</summary>
    private static readonly Regex CatalogDefinition = new(
        @"\A\s*(?:CREATE\s+MACRO\s|PRAGMA\s+create_fts_index\s*\()",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Statements that may follow the rows.</summary>
    private static readonly Regex Constraint = new(
        """\A\s*(?:CREATE\s+VIEW\s|ALTER\s+TABLE\s+(?:(?:\w+|"(?:[^"]|"")+")\s*\.\s*)?(?:\w+|"(?:[^"]|"")+")\s+ADD\s+FOREIGN\s+KEY\s*\()""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Statements that create a table.</summary>
    private static readonly Regex TableDefinition = new(
        @"\A\s*CREATE\s+TABLE\s",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Relations in a schema that an older manifest wrote as catalog keys.</summary>
    private static readonly Regex SchemaKey = new(
        @"\A\s*CREATE\s+(?:TABLE|VIEW)\s+(?<schema>\w+?)\u2040",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>File names that Windows reserves for devices, whatever their extension.</summary>
    private static readonly Regex Device = new(
        @"\A(?:CON|PRN|AUX|NUL|(?:COM|LPT)[0-9])\.",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Simple identifiers.</summary>
    private static readonly Regex Identifier = new(@"\A\w+\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Strict UTF-8 without a byte order mark.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Whether a JSON data file needs the entry form of maps with composite keys.</summary>
    private bool _compositeKeys;

    /// <summary>Gets the data file format.</summary>
    internal SqlTransferFormat Format { get; private init; }

    /// <summary>Gets the exported roles, memberships and privileges.</summary>
    internal SqlSecurityCatalog Security { get; private init; } = SqlSecurityCatalog.Empty;

    /// <summary>Gets the schema statements in dependency order.</summary>
    internal List<string> Schema { get; } = [];

    /// <summary>Gets the tables to load, parents before children.</summary>
    internal List<string> Tables { get; } = [];

    /// <summary>Gets the foreign keys that close a cycle and the views whose columns depend on the rows, added after every table has its rows.</summary>
    internal List<string> Constraints { get; } = [];

    /// <summary>Gets the last generated value of each used sequence.</summary>
    internal List<(string Name, long Current)> Sequences { get; } = [];

    /// <summary>Gets or sets the manifest version, preserving legacy exports without named types.</summary>
    private long ManifestVersion { get; set; } = Version;

    /// <summary>Plans an export of every persistent SQL object.</summary>
    /// <param name="transaction">Owner of the foreign keys.</param>
    /// <param name="catalog">Tables and views.</param>
    /// <param name="sequences">Sequences.</param>
    /// <param name="definitions">Schemas and named declarations.</param>
    /// <param name="queryNames">Binds a view definition and returns its natural column names, and whether they depend on the rows.</param>
    /// <param name="sources">Lists the relations that a view definition reads.</param>
    /// <param name="format">Data file format.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="NotSupportedException">The catalog contains an object that an export cannot represent.</exception>
    internal static async ValueTask<SqlExportPlan> CreateAsync(
        DatabaseTransaction transaction,
        IReadOnlyDictionary<string, ITableState> catalog,
        ImmutableDictionary<string, SqlSequence> sequences,
        SqlDefinitions definitions,
        Func<string, ValueTask<(string[] Names, bool Dynamic)>> queryNames,
        Func<string, List<string>> sources,
        SqlTransferFormat format)
    {
        var types = definitions.Types;
        var plan = new SqlExportPlan { Format = format, ManifestVersion = types.IsEmpty ? Version : NamedTypeVersion, Security = definitions.Security };
        if (!definitions.Schemas.IsEmpty)
        {
            plan.ManifestVersion = QuotedNameVersion;
            plan.AddSchemas([.. definitions.Schemas]);
        }

        var pendingTypes = new List<string>(types.Keys);
        pendingTypes.Sort(StringComparer.OrdinalIgnoreCase);
        while (pendingTypes.Count != 0)
        {
            var name = pendingTypes.Find(candidate => !DependsOnType(types[candidate].Dependencies, pendingTypes))!;
            _ = pendingTypes.Remove(name);
            plan.Schema.Add($"CREATE TYPE {name} AS {types[name].Definition}");
        }

        // A macro is bound when it is called, so macros can precede the tables and macros that they use.
        var macros = new List<string>(definitions.Macros.Keys);
        macros.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var name in macros)
        {
            plan.Schema.Add(definitions.Macros[name].Definition);
        }

        var names = new List<string>(sequences.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            plan.AddSequence(name, sequences[name]);
        }

        await plan.AddRelationsAsync(transaction, catalog, queryNames, sources).ConfigureAwait(false);
        plan.QuoteNames(plan.Schema);
        plan.QuoteNames(plan.Constraints);
        if (plan.RequiresCatalogVersion())
        {
            plan.ManifestVersion = CatalogVersion;
        }
        else if (!plan.Security.IsEmpty)
        {
            plan.ManifestVersion = SecurityVersion;
        }

        return plan;
    }

    /// <summary>Writes a view definition, keeping explicit column labels.</summary>
    /// <param name="name">View name.</param>
    /// <param name="view">View definition.</param>
    /// <param name="queryNames">Binds a definition and returns its natural column names, and whether they depend on the rows.</param>
    /// <returns>The statement, and whether its columns depend on the rows.</returns>
    /// <exception cref="NotSupportedException">The view cannot be read any more, so an import could not create it.</exception>
    internal static async ValueTask<(string Statement, bool Dynamic)> DescribeViewAsync(
        string name,
        SqlView view,
        Func<string, ValueTask<(string[] Names, bool Dynamic)>> queryNames)
    {
        string[] columns = [.. ((ITableState)view).ColumnNames];
        string[] natural;
        bool dynamic;
        try
        {
            (natural, dynamic) = await queryNames(view.Definition).ConfigureAwait(false);
            view.RequireSource(natural);
        }
        catch (Exception error) when (error is FormatException or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            throw new NotSupportedException($"EXPORT DATABASE cannot export the view '{SqlSchemaNames.Display(name)}', because it no longer matches its sources. Replace or drop the view.", error);
        }

        var labels = natural.AsSpan().SequenceEqual(columns) ? string.Empty : $" ({string.Join(", ", columns)})";
        return ($"CREATE VIEW {name}{labels} AS {view.Definition}", dynamic);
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

    /// <summary>Gets the data file name of a table. A name that the directory cannot hold is replaced by the position of the table.</summary>
    /// <param name="index">Position in the tables to load.</param>
    /// <returns>File name without a directory.</returns>
    internal string DataFile(int index)
    {
        var name = Tables[index] + SqlTransferOptions.Extension(Format);
        return ManifestVersion < CatalogVersion || HoldsName(name)
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"table-{index + 1}{SqlTransferOptions.Extension(Format)}");
    }

    /// <summary>Writes the schema script, load script and, last, the completion manifest.</summary>
    /// <param name="directory">Staging directory.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="NotSupportedException">The definitions are too large for a manifest that can be imported.</exception>
    internal async ValueTask WriteAsync(string directory, CancellationToken token)
    {
        await WriteScriptsAsync(directory, token).ConfigureAwait(false);
        await using var stream = new FileStream(Path.Combine(directory, ManifestName), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        WriteManifest(writer);
        await writer.FlushAsync(token).ConfigureAwait(false);
        if (writer.BytesCommitted > MaxManifestBytes)
        {
            throw new NotSupportedException("The definitions of the database are too large to export. An export manifest is limited to 16 MiB.");
        }
    }

    /// <summary>Creates the manifest validation error.</summary>
    /// <returns>The exception.</returns>
    private static InvalidDataException Invalid() => new("The export manifest is not a supported ReactiveDB export.");

    /// <summary>Checks whether every file system can store a data file with the name of its table beside the manifest.</summary>
    /// <param name="file">Table name with the extension of the format.</param>
    /// <returns>Whether the name is free, short enough and not reserved for a device.</returns>
    private static bool HoldsName(string file) =>
        !file.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) && Utf8.GetByteCount(file) <= MaxFileNameBytes && !Device.IsMatch(file);

    /// <summary>Validates manifest content.</summary>
    /// <param name="root">Manifest document.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="InvalidDataException">The manifest is from another version or contains a disallowed value.</exception>
    private static SqlExportPlan Parse(JsonElement root)
    {
        if (root.GetProperty("format").GetString() != Marker || root.GetProperty(VersionProperty).GetInt64() is not (>= Version and <= CatalogVersion))
        {
            throw Invalid();
        }

        var version = root.GetProperty(VersionProperty).GetInt64();
        var security = root.TryGetProperty("security", out var value);
        if (version != CatalogVersion && security != (version == SecurityVersion))
        {
            throw Invalid();
        }

        var plan = new SqlExportPlan
        {
            Format = SqlTransferOptions.ParseFormat(root.GetProperty("data").GetString()!),
            ManifestVersion = version,
            Security = security ? SqlSecurityCatalog.Read(value) : SqlSecurityCatalog.Empty,
        };
        plan.ReadStatements(root);
        plan.ReadTables(root);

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

    /// <summary>Finds another table that a table references and that is not yet planned.</summary>
    /// <param name="child">Candidate table.</param>
    /// <param name="relations">Foreign keys.</param>
    /// <param name="pending">Unplanned tables.</param>
    /// <returns>Catalog key of the referenced table, or null when the candidate need not wait.</returns>
    private static string? PendingParent(string child, ImmutableArray<SqlRelation> relations, List<string> pending)
    {
        foreach (var relation in relations)
        {
            if (relation.Child.Equals(child, StringComparison.OrdinalIgnoreCase)
                && !relation.Parent.Equals(child, StringComparison.OrdinalIgnoreCase)
                && pending.Find(candidate => candidate.Equals(relation.Parent, StringComparison.OrdinalIgnoreCase)) is { } parent)
            {
                return parent;
            }
        }

        return null;
    }

    /// <summary>Finds a table that is part of a cycle when every unplanned table waits for another one.</summary>
    /// <param name="relations">Foreign keys.</param>
    /// <param name="pending">Unplanned tables.</param>
    /// <returns>Catalog key of the table.</returns>
    private static string CycleMember(ImmutableArray<SqlRelation> relations, List<string> pending)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var name = pending[0];
        while (visited.Add(name))
        {
            name = PendingParent(name, relations, pending)!;
        }

        return name;
    }

    /// <summary>Checks whether a relation is not yet planned.</summary>
    /// <param name="pending">Unplanned relations.</param>
    /// <param name="name">Catalog key.</param>
    /// <returns>Whether the relation waits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Pending(List<string> pending, string name) => pending.Exists(candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Formats canonical index terms in key order.</summary>
    /// <param name="index">Index projection.</param>
    /// <param name="columns">Table columns.</param>
    /// <returns>Comma-separated index terms.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string IndexColumns(SqlUniqueIndex index, SqlColumn[] columns) => string.Join(", ", index.Fields(columns));

    /// <summary>Writes the scripts that create the schema and load the rows.</summary>
    /// <param name="directory">Staging directory.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Completion.</returns>
    private async ValueTask WriteScriptsAsync(string directory, CancellationToken token)
    {
        var format = Format.ToString().ToUpperInvariant();
        var schema = new StringBuilder();
        foreach (var statement in Schema)
        {
            _ = schema.Append(statement).Append(";\n");
        }

        var load = new StringBuilder();
        for (var index = 0; index < Tables.Count; index++)
        {
            _ = load.Append(CultureInfo.InvariantCulture, $"COPY {SqlQuotedNames.Restore(Tables[index], schemas: true)} FROM '{DataFile(index)}' (FORMAT {format});\n");
        }

        foreach (var statement in Constraints)
        {
            _ = load.Append(statement).Append(";\n");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "schema.sql"), schema.ToString(), Utf8, token).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(directory, "load.sql"), load.ToString(), Utf8, token).ConfigureAwait(false);
    }

    /// <summary>Writes the manifest.</summary>
    /// <param name="writer">Destination.</param>
    private void WriteManifest(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("format", Marker);
        writer.WriteNumber(VersionProperty, ManifestVersion);
        writer.WriteString("data", Format.ToString().ToLowerInvariant());
        writer.WriteStartArray(SchemaProperty);
        Schema.ForEach(writer.WriteStringValue);
        writer.WriteEndArray();
        writer.WriteStartArray("tables");
        for (var index = 0; index < Tables.Count; index++)
        {
            writer.WriteStartObject();
            writer.WriteString("name", Tables[index]);
            writer.WriteString("file", DataFile(index));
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
        if (Constraints.Count != 0)
        {
            writer.WriteStartArray(ConstraintsProperty);
            Constraints.ForEach(writer.WriteStringValue);
            writer.WriteEndArray();
        }

        if (!Security.IsEmpty)
        {
            writer.WritePropertyName("security");
            Security.Write(writer);
        }

        writer.WriteEndObject();
    }

    /// <summary>Reads the statements that the manifest version may contain.</summary>
    /// <param name="root">Manifest document.</param>
    /// <exception cref="InvalidDataException">A statement is not allowed.</exception>
    private void ReadStatements(JsonElement root)
    {
        var newest = ManifestVersion == CatalogVersion;
        foreach (var item in root.GetProperty(SchemaProperty).EnumerateArray())
        {
            var statement = item.GetString()!;
            Schema.Add(newest && CatalogDefinition.IsMatch(statement) ? statement : Require(Definition, statement));
        }

        if (ManifestVersion < QuotedNameVersion)
        {
            DeclareSchemas();
        }

        if (!root.TryGetProperty(ConstraintsProperty, out var constraints))
        {
            return;
        }

        foreach (var item in newest ? constraints.EnumerateArray() : throw Invalid())
        {
            Constraints.Add(Require(Constraint, item.GetString()!));
        }
    }

    /// <summary>Declares the schemas that a manifest from before schema statements names only in its relations.</summary>
    private void DeclareSchemas()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var statement in Schema)
        {
            if (SchemaKey.Match(statement) is { Success: true } match)
            {
                _ = names.Add(match.Groups[SchemaProperty].Value);
            }
        }

        AddSchemas([.. names]);
    }

    /// <summary>Reads the tables to load. Each created table must be listed once with its own data file.</summary>
    /// <param name="root">Manifest document.</param>
    /// <exception cref="InvalidDataException">A table is repeated, missing or has another file name.</exception>
    private void ReadTables(JsonElement root)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in root.GetProperty("tables").EnumerateArray())
        {
            var name = Require(Identifier, item.GetProperty("name").GetString()!);
            Tables.Add(names.Add(name) ? name : throw Invalid());
            if (item.GetProperty("file").GetString() != DataFile(Tables.Count - 1))
            {
                throw Invalid();
            }
        }

        if (Schema.FindAll(TableDefinition.IsMatch).Count != Tables.Count)
        {
            throw Invalid();
        }
    }

    /// <summary>Checks whether the plan has content that only the newest manifest version describes.</summary>
    /// <returns>Whether older releases cannot import the export.</returns>
    private bool RequiresCatalogVersion() =>
        _compositeKeys
        || Constraints.Count != 0
        || Schema.Exists(CatalogDefinition.IsMatch)
        || Tables.Exists(table => !HoldsName(table + SqlTransferOptions.Extension(Format)));

    /// <summary>Adds the persistent tables and views, each after the relations that it needs.</summary>
    /// <param name="transaction">Owner of the foreign keys.</param>
    /// <param name="catalog">Tables and views.</param>
    /// <param name="queryNames">Binds a view definition and returns its natural column names, and whether they depend on the rows.</param>
    /// <param name="sources">Lists the relations that a view definition reads.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="NotSupportedException">The catalog contains a relation that an export cannot represent.</exception>
    private async ValueTask AddRelationsAsync(
        DatabaseTransaction transaction,
        IReadOnlyDictionary<string, ITableState> catalog,
        Func<string, ValueTask<(string[] Names, bool Dynamic)>> queryNames,
        Func<string, List<string>> sources)
    {
        var tables = new List<string>();
        var views = new List<string>();
        var names = new List<string>(catalog.Keys);
        _ = names.RemoveAll(SqlSchemaNames.IsTemporary);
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
            var name = tables.Find(child => PendingParent(child, transaction.Relations, tables) is null) ?? CycleMember(transaction.Relations, tables);
            _ = tables.Remove(name);
            var table = (SqlTable)catalog[name];
            AddTable(name, table, Postpone(transaction, name, table.Layout, tables));
        }

        var late = new List<string>();
        while (views.Count != 0)
        {
            var name = views.Find(view => !sources(((SqlView)catalog[view]).Definition).Exists(source => Pending(views, source)))!;
            _ = views.Remove(name);
            var view = (SqlView)catalog[name];
            var (statement, dynamic) = await DescribeViewAsync(name, view, queryNames).ConfigureAwait(false);
            if (!dynamic && !sources(view.Definition).Exists(source => Pending(late, source)))
            {
                Schema.Add(statement);
                continue;
            }

            // The columns of a dynamic view come from the rows, so it follows them together with the views that read it.
            late.Add(name);
            Constraints.Add(statement);
        }
    }

    /// <summary>Puts the user schemas before the objects that they own.</summary>
    /// <param name="names">Distinct schema names.</param>
    private void AddSchemas(List<string> names)
    {
        names.Sort(StringComparer.OrdinalIgnoreCase);
        Schema.InsertRange(0, names.ConvertAll(static name => $"CREATE SCHEMA IF NOT EXISTS {name}"));
    }

    /// <summary>Writes quoted and schema-qualified names as SQL and marks the manifest when it has any.</summary>
    /// <param name="statements">Planned statements.</param>
    private void QuoteNames(List<string> statements)
    {
        for (var index = 0; index < statements.Count; index++)
        {
            var statement = SqlQuotedNames.Restore(statements[index], schemas: true);
            if (statement == statements[index])
            {
                continue;
            }

            ManifestVersion = QuotedNameVersion;
            statements[index] = statement;
        }
    }

    /// <summary>Moves the foreign keys to unplanned tables behind the rows.</summary>
    /// <param name="transaction">Staged catalog.</param>
    /// <param name="name">Table name.</param>
    /// <param name="layout">Table declaration.</param>
    /// <param name="pending">Unplanned tables.</param>
    /// <returns>Declaration of the table without these foreign keys.</returns>
    private string Postpone(DatabaseTransaction transaction, string name, SqlLayout layout, List<string> pending)
    {
        foreach (var reference in layout.References)
        {
            if (!Pending(pending, reference.Parent))
            {
                continue;
            }

            var target = reference.Target.Length == 0 ? string.Empty : $" ({string.Join(", ", reference.Target)})";
            Constraints.Add($"ALTER TABLE {name} ADD FOREIGN KEY ({string.Join(", ", reference.Local)}) REFERENCES {reference.Parent}{target}");
            layout = new(new SqlSchemaText(layout, new(reference.Parent, transaction), false).Render());
        }

        return layout.Declaration;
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
    /// <param name="declaration">Columns and constraints.</param>
    private void AddTable(string name, SqlTable table, string declaration)
    {
        Tables.Add(name);
        Schema.Add($"CREATE TABLE {name} ({declaration})");
        var columns = table.Layout.Columns;
        _compositeKeys |= Format == SqlTransferFormat.Json && Array.Exists(columns, static column => SqlCopyJsonMap.HasCompositeKeys(column.TypeName));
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

        // Views can search the index, so it precedes them and follows the rows as they are loaded.
        if (table.FullText is { } search)
        {
            Schema.Add(search.Statement(name));
        }
    }
}
