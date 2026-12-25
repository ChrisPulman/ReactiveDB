// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Plans mutation equality predicates after ordinary predicate binding.</summary>
internal sealed partial class SqlMutationJoin<T>
{
    /// <summary>Only complete conjunctions of direct comparisons qualify.</summary>
    private static readonly Regex Conjunction = new(@"\bAND\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Builds a common lookup for update, delete and merge.</summary>
    /// <param name="condition">Fully bound predicate text.</param>
    /// <param name="columns">Destination accessors.</param>
    /// <returns>Null when general predicate evaluation is necessary.</returns>
    internal SqlMutationPlan<T>? Key(string condition, IReadOnlyDictionary<string, Func<T, object?>> columns)
    {
        if (Component(condition, columns) is { } single)
        {
            var keys = new SqlJoinKeys([], single.Safe);
            return new(row => keys.Scalar(row[single.Field]), row => keys.Scalar(single.Read(row)), keys);
        }

        var terms = Conjunction.Split(condition);
        if (terms.Length == 1)
        {
            return null;
        }

        var types = SqlTableSource.OutputTypes(_source.Names.Length, _source.Origin);
        var parts = new (Func<T, object?> Read, string Field, bool Safe)[terms.Length];
        for (var index = 0; index < terms.Length; index++)
        {
            if (Component(ComparisonText(terms[index]), columns) is not { } part || !Compatible(part.Read, part.Field, types))
            {
                return null;
            }

            parts[index] = part;
        }

        var compound = new SqlMutationComposite<T>(parts);
        return new(compound.Source, compound.Probe, compound);
    }

    /// <summary>Removes grouping around complete comparisons in a validated conjunction.</summary>
    /// <param name="term">Segment between conjunctions.</param>
    /// <returns>Direct comparison text, retaining any embedded expression syntax.</returns>
    private static string ComparisonText(string term)
    {
        var text = term.AsSpan().Trim();
        while (text.StartsWith('('))
        {
            text = text[1..].TrimStart();
        }

        while (text.EndsWith(')'))
        {
            text = text[..^1].TrimEnd();
        }

        return text.ToString();
    }

    /// <summary>Requires compatible declared comparison domains so hash misses cannot hide type errors.</summary>
    /// <param name="read">Target accessor.</param>
    /// <param name="field">Source label.</param>
    /// <param name="types">Source catalog declarations.</param>
    /// <returns>Whether direct key equality preserves the predicate comparison.</returns>
    private bool Compatible(Func<T, object?> read, string field, string?[] types)
    {
        var index = Array.FindIndex(_source.Names, name => field.Equals(name, StringComparison.OrdinalIgnoreCase));
        var source = types[index];
        var target = SqlCast.ScalarDeclaration(read);
        if (source is null || target is null)
        {
            return false;
        }

        var left = SqlTypeInfo.Describe(SqlOrigin.Resolve(source));
        var right = SqlTypeInfo.Describe(target);
        return left.Name == right.Name || (left.Radix is not null && right.Radix is not null);
    }
}
