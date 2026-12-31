// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compiles merge actions against one transaction snapshot.</summary>
internal sealed partial class SqlWriter<TKey, TRow>
{
    /// <summary>Buffers the source and dispatches one atomic write.</summary>
    /// <param name="text">Source and actions.</param>
    /// <param name="target">Target correlation name.</param>
    /// <param name="bindings">Target columns.</param>
    /// <param name="context">Statement catalog.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <returns>Number of changed rows.</returns>
    private async ValueTask<long> MergeIntoAsync(string text, string target, Dictionary<string, Func<TRow, object?>> bindings, SqlWriteContext context, CancellationToken token)
    {
        var plan = SqlMergeClause.Parse(text);
        var relation = new SqlMutationInput(string.Empty, plan.Source, string.Empty).Bind(context, token);
        var combined = new Dictionary<string, Func<TRow, object?>>(bindings, StringComparer.OrdinalIgnoreCase);
        var join = new SqlMutationJoin<TRow>(target, relation, combined);
        var condition = plan.Shared ? SqlMergeClause.Shared(plan.Condition, target, relation.Alias) : plan.Condition;
        var predicate = Filter(condition, combined);
        var incoming = new Dictionary<string, Func<TRow, object?>>(StringComparer.OrdinalIgnoreCase);
        SqlStatementBindings.Capture(bindings)?.Map(incoming);
        foreach (var name in relation.Input.Names)
        {
            var qualified = $"{relation.Alias}.{name}";
            incoming.Add(qualified, combined[qualified]);
            incoming.Add(name, combined[qualified]);
        }

        var batch = new SqlMergeBatch<TKey, TRow>(keySelector, returning);
        foreach (var clause in plan.Clauses)
        {
            var scope = clause.Scope switch
            {
                SqlMergeClause.Incoming => incoming,
                SqlMergeClause.Stored => bindings,
                _ => combined,
            };
            var create = Constructor(clause, scope, target, relation.Alias, relation.Input.Names);
            batch.Add(clause, Filter(clause.Condition, scope), create);
        }

        var rows = await SqlStatementLimits.Active.CollectAsync(relation.Input.Rows, token).ConfigureAwait(false);
        var source = new SqlMergeSource<TRow>(rows, join, predicate, token);
        var stored = (long)table.Current.Rows.Count;
        if (join.Key(condition, columns) is { } key)
        {
            await AsyncWork.BeforeScan(stored + rows.Count, token);
            source.Index(key);
        }
        else
        {
            await AsyncWork.BeforeScan((stored + 1) * (rows.Count + 1), token);
        }

        batch.Execute(table, source, token);
        return batch.Count;
    }

    /// <summary>Chooses the row constructor for one branch.</summary>
    /// <param name="clause">Parsed branch.</param>
    /// <param name="scope">Accessible columns.</param>
    /// <param name="target">Target alias.</param>
    /// <param name="source">Source alias.</param>
    /// <param name="names">Source projection.</param>
    /// <returns>Bound constructor or null for actions without a replacement.</returns>
    private Func<TRow, TRow>? Constructor(SqlMergeClause clause, Dictionary<string, Func<TRow, object?>> scope, string target, string source, string[] names)
    {
        var action = clause.Action;
        if (action["insert"].Success)
        {
            return InsertRow(clause, scope, names);
        }

        if (!action["update"].Success)
        {
            return null;
        }

        var assignments = action["assign"].Value;
        if (assignments.Length == 0)
        {
            var targets = Targets(action, names, true);
            var pairs = new string[targets.Length];
            for (var index = 0; index < targets.Length; index++)
            {
                pairs[index] = $"{targets[index]} = {source}.{names[index]}";
            }

            assignments = string.Join(", ", pairs);
        }

        return Replacement(assignments, scope, target, static row => row);
    }

    /// <summary>Binds insert expressions once and supplies defaults for omitted fields.</summary>
    /// <param name="clause">Insert branch.</param>
    /// <param name="scope">Source columns.</param>
    /// <param name="names">Projected fields.</param>
    /// <returns>Constructor for each unmatched input.</returns>
    private Func<TRow, TRow> InsertRow(SqlMergeClause clause, Dictionary<string, Func<TRow, object?>> scope, string[] names)
    {
        var create = RequireFactory();
        var action = clause.Action;
        var values = action["values"];
        var expressions = values.Success ? SqlGrammar.Split(values.Value) : names;
        var targets = action["defaults"].Success ? [] : Targets(action, expressions, !values.Success);
        var reads = new Func<TRow, object?>[targets.Length];
        for (var index = 0; index < targets.Length; index++)
        {
            reads[index] = values.Success ? Assignment(expressions[index], scope) : scope[expressions[index]];
        }

        return row =>
        {
            var fields = new Dictionary<string, object?>(columns.Count, StringComparer.OrdinalIgnoreCase);
            if (targets.Length < columns.Count)
            {
                foreach (var column in columns.Keys)
                {
                    fields.Add(column, options.Defaults?[column]);
                }
            }

            for (var index = 0; index < targets.Length; index++)
            {
                fields[targets[index]] = reads[index](row);
            }

            return create(fields);
        };
    }
}
