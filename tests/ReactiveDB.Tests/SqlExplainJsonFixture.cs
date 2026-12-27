// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Reads structured plans and checks them against the published schema.</summary>
internal static class SqlExplainJsonFixture
{
    /// <summary>Result column of a structured plan.</summary>
    internal const string Column = "explain_json";

    /// <summary>Operator list of a document.</summary>
    internal const string Nodes = "nodes";

    /// <summary>Published schema.</summary>
    private static readonly JsonSchemaValidator Schema = new(JsonElement.Parse(Resource("explain-v1.schema.json")));

    /// <summary>Reads an embedded document.</summary>
    /// <param name="name">Logical resource name.</param>
    /// <returns>Document text.</returns>
    internal static string Resource(string name)
    {
        using var stream = typeof(SqlExplainJsonFixture).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Lists schema violations.</summary>
    /// <param name="json">Plan text.</param>
    /// <returns>Violations.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static List<string> Violations(string json) => Schema.Validate(JsonElement.Parse(json));

    /// <summary>Reads the text of one plan.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="sql">Query to explain.</param>
    /// <param name="analyze">Whether to execute the query.</param>
    /// <returns>JSON text.</returns>
    internal static async Task<string> TextAsync(Database database, string sql, bool analyze)
    {
        var options = analyze ? "ANALYZE, FORMAT JSON" : "FORMAT JSON";
        var rows = await database.Current.QuerySql($"EXPLAIN ({options}) {sql}", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        return (string)rows[0][Column]!;
    }

    /// <summary>Reads one plan and checks its schema and its operator relationships.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="sql">Query to explain.</param>
    /// <param name="analyze">Whether to execute the query.</param>
    /// <returns>Valid document.</returns>
    internal static async Task<JsonElement> ReadAsync(Database database, string sql, bool analyze)
    {
        var text = await TextAsync(database, sql, analyze);
        await Assert.That((sql, string.Join('\n', Violations(text)))).IsEqualTo((sql, string.Empty));
        var plan = JsonElement.Parse(text);
        await Assert.That(plan.GetProperty("mode").GetString()).IsEqualTo(analyze ? "analyze" : "plan");
        var index = 0;
        foreach (var node in plan.GetProperty(Nodes).EnumerateArray())
        {
            await Assert.That(node.GetProperty("id").GetInt32()).IsEqualTo(index);
            var parent = node.GetProperty("parent");
            await Assert.That(parent.ValueKind == JsonValueKind.Null).IsEqualTo(index == 0);
            await Assert.That(node.GetProperty("role").GetString() == "root").IsEqualTo(index == 0);
            await Assert.That(index == 0 || parent.GetInt32() < index).IsTrue();
            index++;
        }

        return plan;
    }

    /// <summary>Renders the operators as nested text, for example <c>join(input:scan, input:scan)</c>.</summary>
    /// <param name="plan">Plan document.</param>
    /// <returns>Operator tree.</returns>
    internal static string Tree(JsonElement plan)
    {
        var nodes = new List<JsonElement>();
        foreach (var node in plan.GetProperty(Nodes).EnumerateArray())
        {
            nodes.Add(node);
        }

        var text = new StringBuilder();
        Render(nodes, 0, text);
        return text.ToString();
    }

    /// <summary>Reads one operator property.</summary>
    /// <param name="plan">Plan document.</param>
    /// <param name="id">Operator identity.</param>
    /// <param name="name">Property name.</param>
    /// <returns>Raw JSON value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Property(JsonElement plan, int id, string name) =>
        plan.GetProperty(Nodes)[id].GetProperty("properties").GetProperty(name).GetRawText();

    /// <summary>Renders one operator and its children.</summary>
    /// <param name="nodes">All operators.</param>
    /// <param name="id">Current operator.</param>
    /// <param name="text">Output.</param>
    private static void Render(List<JsonElement> nodes, int id, StringBuilder text)
    {
        _ = text.Append(nodes[id].GetProperty("operator").GetString());
        var separator = "(";
        for (var child = id + 1; child < nodes.Count; child++)
        {
            if (nodes[child].GetProperty("parent").GetInt32() != id)
            {
                continue;
            }

            _ = text.Append(CultureInfo.InvariantCulture, $"{separator}{nodes[child].GetProperty("role").GetString()}:");
            Render(nodes, child, text);
            separator = ", ";
        }

        _ = text.Append(separator == "(" ? string.Empty : ")");
    }
}
