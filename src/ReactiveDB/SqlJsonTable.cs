// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds constant and correlated JSON traversal relations.</summary>
internal static class SqlJsonTable
{
    /// <summary>Maximum number of traversal arguments.</summary>
    private const int MaximumArguments = 2;

    /// <summary>Column label grammar group.</summary>
    private const string ColumnGroup = "column";

    /// <summary>Text SQL declaration.</summary>
    private const string StringType = "VARCHAR";

    /// <summary>Signed integer SQL declaration.</summary>
    private const string SignedType = "BIGINT";

    /// <summary>Virtual row identifier column.</summary>
    private const string RowId = "rowid";

    /// <summary>Finds a JSON source while skipping quoted SQL literals.</summary>
    private static readonly Regex Source = new(
        @"'(?:[^']|'')*'|\bFROM\s+(?<function>json_each|json_tree)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Function inputs outside SQL strings.</summary>
    private static readonly Regex Inputs = new(
        @"'(?:[^']|'')*'|(?<prefix>\bJOIN(?:\s+LATERAL)?|,\s*(?:LATERAL\s+)?)(?:\s*)(?<call>(?:json_each|json_tree)\s*\()",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Visible output names in their defined order.</summary>
    private static readonly string[] Names = ["key", "value", "type", "atom", "id", "parent", "fullkey", "path"];

    /// <summary>Binds a traversal source without embedding argument values in SQL.</summary>
    /// <param name="sql">Selection text.</param>
    /// <param name="queries">Bound subqueries.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>A bound traversal or null for another source.</returns>
    /// <exception cref="FormatException">Invalid traversal arguments.</exception>
    internal static SqlResult? Bind(string sql, SqlSubqueries? queries, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        for (var source = Source.Match(sql); source.Success; source = source.NextMatch())
        {
            if (!source.Groups["function"].Success)
            {
                continue;
            }

            var close = SqlNesting.Close(sql, source.Index + source.Length);
            var name = source.Groups["function"].Value;
            var statement = Projection(SqlGrammar.Parse(string.Concat(sql.AsSpan(0, source.Index), "FROM ", name, sql.AsSpan(close + 1))));
            var names = Aliases(statement);
            var columns = Columns(names);
            var arguments = SqlGrammar.Split(sql[(source.Index + source.Length)..close]);
            if (arguments.Length > MaximumArguments)
            {
                throw new FormatException("JSON traversal requires a document and an optional path.");
            }

            var jsonArgument = Argument(arguments[0], queries);
            var rootArgument = Argument(arguments.Length == MaximumArguments ? arguments[1] : "'$'", queries);
            var rows = ReadBound(jsonArgument, rootArgument, name.Equals("json_tree", StringComparison.OrdinalIgnoreCase), token);
            rows = rows.Select(row => Rename(row, names));
            var qualified = new Dictionary<string, Func<Row, object?>>(columns, StringComparer.OrdinalIgnoreCase);
            SqlProjection.Qualify(statement, columns, qualified);
            var result = SqlExtensions.Bind(rows, statement, qualified, token, names, queries);
            return Bare(statement)
                ? result with
                {
                    Rows = rows,
                    Origin = new(null, statement, Array.ConvertAll(Names, Declaration))
                    {
                        Hidden = new(StringComparer.OrdinalIgnoreCase) { ["json"] = "JSON", ["root"] = StringType, [RowId] = SignedType },
                    },
                }
                : result;
        }

        return null;
    }

    /// <summary>Normalizes dependent function inputs to reusable derived relations.</summary>
    /// <param name="sql">Original statement.</param>
    /// <returns>Normalized statement.</returns>
    internal static string Expand(string sql)
    {
        if (!sql.Contains("json_each", StringComparison.OrdinalIgnoreCase) && !sql.Contains("json_tree", StringComparison.OrdinalIgnoreCase))
        {
            return sql;
        }

        var matches = Inputs.Matches(sql);
        for (var index = matches.Count - 1; index >= 0; index--)
        {
            var match = matches[index];
            if (!match.Groups["call"].Success)
            {
                continue;
            }

            var close = SqlNesting.Close(sql, match.Index + match.Length);
            var prefix = match.Groups["prefix"].Value;
            if (prefix.StartsWith(','))
            {
                prefix = ", LATERAL";
            }

            var call = sql[match.Groups["call"].Index..(close + 1)];
            var suffix = SqlNesting.SkipAlias(sql[(close + 1)..], out var aliases);
            var labels = aliases.Length == 0 ? string.Empty : $" AS __json_labels({aliases})";
            sql = $"{sql[..match.Index]}{prefix} (SELECT * FROM {call}{labels}){suffix}";
        }

        return sql;
    }

    /// <summary>Expands qualified stars while excluding virtual fields.</summary>
    /// <param name="statement">Selection over the replacement source name.</param>
    /// <returns>Selection with visible qualified fields.</returns>
    /// <exception cref="FormatException">Unsupported joins or invalid column aliases.</exception>
    internal static Match Projection(Match statement)
    {
        if (statement.Groups["right"].Success)
        {
            throw new FormatException("JSON table joins must be expanded before binding.");
        }

        var qualifier = SqlProjection.Source(statement, false);
        var selection = statement.Groups["select"];
        var terms = SqlGrammar.Split(selection.Value);
        for (var index = 0; index < terms.Length; index++)
        {
            if (!terms[index].StartsWith($"{qualifier}.*", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var names = Aliases(statement);
            var fields = new string[names.Length];
            for (var field = 0; field < fields.Length; field++)
            {
                fields[field] = $"{qualifier}.{names[field]}";
            }

            var selected = new SqlStar(names, fields).Select(terms[index]);
            var output = new string[selected.Count];
            for (var field = 0; field < output.Length; field++)
            {
                output[field] = $"{selected[field].Value} AS {selected[field].Name}";
            }

            terms[index] = string.Join(",", output);
        }

        return SqlGrammar.Parse(string.Concat(statement.ValueSpan[..selection.Index], string.Join(",", terms), statement.ValueSpan[(selection.Index + selection.Length)..]));
    }

    /// <summary>Detects an unmodified wildcard scan with optional labels.</summary>
    /// <param name="statement">Traversal selection.</param>
    /// <returns>Whether all raw rows are selected.</returns>
    private static bool Bare(Match statement)
    {
        var group = statement.Groups["alias"].Success ? statement.Groups["alias"] : statement.Groups["table"];
        if (statement.Groups[ColumnGroup].Success)
        {
            group = statement.Groups[ColumnGroup];
        }

        var suffix = statement.ValueSpan[(group.Index + group.Length)..].Trim();
        return statement.Groups["select"].Value == "*" && !statement.Groups["unique"].Success && (suffix.IsEmpty || suffix.SequenceEqual(")"));
    }

    /// <summary>Resolves a partial list of visible source labels.</summary>
    /// <param name="statement">Source statement.</param>
    /// <returns>Visible source names.</returns>
    /// <exception cref="FormatException">Invalid source label count or duplicate names.</exception>
    private static string[] Aliases(Match statement)
    {
        var names = (string[])Names.Clone();
        if (statement.Groups[ColumnGroup].Success)
        {
            var aliases = SqlGrammar.Split(statement.Groups[ColumnGroup].Value);
            if (aliases.Length > names.Length)
            {
                throw new FormatException("Too many JSON traversal column aliases.");
            }

            aliases.CopyTo(names, 0);
            if (new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length
                || Array.Exists(names, static name => name.Equals("json", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("root", StringComparison.OrdinalIgnoreCase)
                    || name.Equals(RowId, StringComparison.OrdinalIgnoreCase)))
            {
                throw new FormatException("JSON traversal aliases must be unique.");
            }
        }

        return names;
    }

    /// <summary>Relabels visible fields while retaining virtual fields.</summary>
    /// <param name="row">Traversal row.</param>
    /// <param name="names">Visible labels.</param>
    /// <returns>Relabeled row.</returns>
    private static Dictionary<string, object?> Rename(Row row, string[] names)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            result.Add(names[index], row[Names[index]]);
        }

        result.Add("json", row["json"]);
        result.Add("root", row["root"]);
        result.Add(RowId, row[RowId]);
        return result;
    }

    /// <summary>Binds an argument without putting document values into SQL.</summary>
    /// <param name="text">Argument expression.</param>
    /// <param name="queries">Enclosing parameters.</param>
    /// <returns>Bound scalar reader.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Func<int, object?> Argument(string text, SqlSubqueries? queries) =>
        new SqlExpression<int>(text, [], predicate: true) { Outer = queries?.Outer }.Bind();

    /// <summary>Reads argument cells anew for every dependent scan.</summary>
    /// <param name="json">Document reader.</param>
    /// <param name="root">Path reader.</param>
    /// <param name="tree">Recursive mode.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Traversal rows.</returns>
    /// <exception cref="FormatException">An argument has an invalid type.</exception>
    private static async IAsyncEnumerable<Row> ReadBound(Func<int, object?> json, Func<int, object?> root, bool tree, [EnumeratorCancellation] CancellationToken token)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var document = json(0);
        var path = root(0);
        if (document is not null and not string || path is not null and not string)
        {
            throw new FormatException("JSON table arguments must be text or NULL.");
        }

        foreach (var row in Read((string?)document, (string?)path, tree, token))
        {
            yield return row;
        }
    }

    /// <summary>Creates typed accessors including virtual columns.</summary>
    /// <param name="visible">Visible source labels.</param>
    /// <returns>Unqualified input mapping.</returns>
    private static Dictionary<string, Func<Row, object?>> Columns(string[] visible)
    {
        var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
        string[] names = [.. visible, "json", "root", RowId];
        foreach (var column in names)
        {
            var position = Array.IndexOf(visible, column);
            var type = Declaration(position < 0 ? column : Names[position]);
            columns.Add(column, SqlDeclaredReader<Row>.Bind(row => row[column], type));
        }

        return columns;
    }

    /// <summary>Gets the declaration of a traversal column.</summary>
    /// <param name="column">Traversal field.</param>
    /// <returns>SQL declaration.</returns>
    private static string Declaration(string column) => column switch
    {
        "value" or "atom" or "json" => "JSON",
        "id" or "parent" => "UBIGINT",
        RowId => SignedType,
        _ => StringType,
    };

    /// <summary>Owns the parsed document until traversal completes or is disposed.</summary>
    /// <param name="json">Constant document.</param>
    /// <param name="root">Optional selection path.</param>
    /// <param name="tree">Whether to include recursive descendants.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Materialized column values with no escaping document references.</returns>
    private static IEnumerable<Row> Read(string? json, string? root, bool tree, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (json is null || root is null)
        {
            yield break;
        }

        using var document = Parse(json);
        var matches = SqlJsonWildcard.Resolve(document.RootElement, root);
        var selected = matches is null ? SqlJsonInspect.ResolvePath(document.RootElement, root) : null;
        if (matches is null && selected is null)
        {
            yield break;
        }

        var next = 1UL;
        var rowid = 0L;
        var first = new Node(document.RootElement, null, 0, null, "$", "$", 0);
        foreach (var node in Select(Walk(first, () => next++, token), selected, matches, tree))
        {
            yield return Values(node, json, root, rowid);
            rowid++;
        }
    }

    /// <summary>Selects ordered subtrees in one document traversal.</summary>
    /// <param name="nodes">Original document traversal.</param>
    /// <param name="selected">Single selected root, if no wildcard exists.</param>
    /// <param name="matches">Ordered wildcard roots, or null for a single root.</param>
    /// <param name="tree">Whether to include descendants recursively.</param>
    /// <returns>Selected rows.</returns>
    private static IEnumerable<Node> Select(IEnumerable<Node> nodes, JsonElement? selected, List<JsonElement>? matches, bool tree)
    {
        using var iterator = nodes.GetEnumerator();
        _ = iterator.MoveNext();
        var count = matches?.Count ?? 1;
        for (var index = 0; index < count; index++)
        {
            var target = matches is null ? selected!.Value : matches[index];
            while (!iterator.Current.Element.Equals(target))
            {
                _ = iterator.MoveNext();
            }

            foreach (var node in Subtree(iterator, tree))
            {
                yield return node;
            }
        }
    }

    /// <summary>Emits the selected root and its requested descendants.</summary>
    /// <param name="iterator">Traversal positioned at the selected root.</param>
    /// <param name="tree">Whether to include all descendants.</param>
    /// <returns>Selected subtree rows.</returns>
    private static IEnumerable<Node> Subtree(IEnumerator<Node> iterator, bool tree)
    {
        var root = iterator.Current;
        if (tree || root.Element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            yield return root with { Key = null, Parent = null, Path = root.Fullkey };
        }

        while (iterator.MoveNext() && iterator.Current.Depth > root.Depth)
        {
            var child = iterator.Current;
            if (tree || child.Depth == root.Depth + 1)
            {
                yield return tree ? child : child with { Parent = null };
            }
        }
    }

    /// <summary>Materializes independent column values for a traversal node.</summary>
    /// <param name="node">Scoped traversal node.</param>
    /// <param name="json">Original JSON argument.</param>
    /// <param name="root">Original path argument.</param>
    /// <param name="rowid">Output row number.</param>
    /// <returns>Projected input row.</returns>
    private static Dictionary<string, object?> Values(in Node node, string json, string root, long rowid)
    {
        var value = Serialize(node.Element);
        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["key"] = node.Key,
            ["value"] = value,
            ["type"] = Type(node.Element),
            ["atom"] = node.Element.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Null ? null : value,
            ["id"] = node.Id,
            ["parent"] = node.Parent,
            ["fullkey"] = node.Fullkey,
            ["path"] = node.Path,
            ["json"] = json,
            ["root"] = root,
            [RowId] = rowid,
        };
    }

    /// <summary>Wraps JSON parser errors in the SQL error contract.</summary>
    /// <param name="json">Document text.</param>
    /// <returns>Owned document.</returns>
    /// <exception cref="FormatException">Malformed JSON.</exception>
    private static JsonDocument Parse(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException error)
        {
            throw new FormatException("Invalid JSON document.", error);
        }
    }

    /// <summary>Visits values in parse order, counting object keys in identifiers.</summary>
    /// <param name="node">Current value and position.</param>
    /// <param name="next">Identifier allocator.</param>
    /// <param name="token">Traversal cancellation.</param>
    /// <returns>Depth first nodes.</returns>
    private static IEnumerable<Node> Walk(Node node, Func<ulong> next, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        yield return node;
        foreach (var child in Children(node, next))
        {
            foreach (var descendant in Walk(child, next, token))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>Allocates immediate child identifiers in document order.</summary>
    /// <param name="node">Parent value and position.</param>
    /// <param name="next">Identifier allocator.</param>
    /// <returns>Immediate children.</returns>
    private static IEnumerable<Node> Children(Node node, Func<ulong> next)
    {
        if (node.Element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.Element.EnumerateObject())
            {
                _ = next();
                yield return new(property.Value, property.Name, next(), node.Id, $"{node.Fullkey}.{Escape(property.Name)}", node.Fullkey, node.Depth + 1);
            }
        }
        else if (node.Element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in node.Element.EnumerateArray())
            {
                var member = index.ToString(CultureInfo.InvariantCulture);
                index++;
                yield return new(item, member, next(), node.Id, $"{node.Fullkey}[{member}]", node.Fullkey, node.Depth + 1);
            }
        }
    }

    /// <summary>Quotes property names containing JSONPath punctuation.</summary>
    /// <param name="member">Object key.</param>
    /// <returns>Escaped path component.</returns>
    private static string Escape(string member)
    {
        foreach (var character in member)
        {
            if (!char.IsLetterOrDigit(character) && character != '_')
            {
                return $"\"{JsonEncodedText.Encode(member)}\"";
            }
        }

        return member.Length == 0 ? "\"\"" : member;
    }

    /// <summary>Reports the scalar or container SQL type.</summary>
    /// <param name="element">JSON value.</param>
    /// <returns>SQL type name.</returns>
    private static string Type(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            return "OBJECT";
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            return "ARRAY";
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return "VARCHAR";
        }

        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return "BOOLEAN";
        }

        return element.ValueKind == JsonValueKind.Null ? "NULL" : NumericType(element);
    }

    /// <summary>Reports the exact integral or floating JSON numeric type.</summary>
    /// <param name="element">JSON number.</param>
    /// <returns>Numeric SQL type.</returns>
    private static string NumericType(JsonElement element)
    {
        if (element.TryGetUInt64(out _))
        {
            return "UBIGINT";
        }

        return element.TryGetInt64(out _) ? SignedType : "DOUBLE";
    }

    /// <summary>Materializes JSON text without reflection or document lifetime dependencies.</summary>
    /// <param name="element">Value to write.</param>
    /// <returns>Compact JSON.</returns>
    private static string Serialize(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            element.WriteTo(writer);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>A value and its position in the original document.</summary>
    /// <param name="Element">Scoped JSON value.</param>
    /// <param name="Key">Relative key.</param>
    /// <param name="Id">Parse order identifier.</param>
    /// <param name="Parent">Parent identifier.</param>
    /// <param name="Fullkey">Value path.</param>
    /// <param name="Path">Parent path.</param>
    /// <param name="Depth">Container nesting depth.</param>
    private readonly record struct Node(JsonElement Element, string? Key, ulong Id, ulong? Parent, string Fullkey, string Path, int Depth);
}
