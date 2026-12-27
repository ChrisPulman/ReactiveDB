// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Construction and search parameters of a stored vector index.</summary>
/// <param name="Metric">Ranking metric.</param>
/// <param name="Links">Target links for each node above the base layer.</param>
/// <param name="ConstructionBreadth">Candidates examined while a node is linked.</param>
/// <param name="SearchBreadth">Smallest number of candidates that a search retains.</param>
/// <param name="Recall">Declared recall of the calibration sample.</param>
/// <param name="Seed">Seed for layer selection and calibration queries.</param>
internal sealed record SqlVectorOptions(VectorSearchMetric Metric, int Links, int ConstructionBreadth, int SearchBreadth, decimal Recall, int Seed)
{
    /// <summary>Default links.</summary>
    private const int DefaultLinks = 16;

    /// <summary>Default construction breadth.</summary>
    private const int DefaultConstruction = 128;

    /// <summary>Default search breadth.</summary>
    private const int DefaultSearch = 64;

    /// <summary>Default declared recall.</summary>
    private const decimal DefaultRecall = 0.95M;

    /// <summary>Most links for each node.</summary>
    private const int MaximumLinks = 64;

    /// <summary>Largest accepted breadth.</summary>
    private const int MaximumBreadth = 65_536;

    /// <summary>Accepted metric names in enumeration order.</summary>
    private static readonly string[] Metrics = ["l2", "cosine", "inner_product"];

    /// <summary>One assignment in a WITH list.</summary>
    private static readonly Regex Assignment = new(
        @"\A\s*(?<name>\w+)\s*=\s*(?:'(?<value>\w+)'|(?<value>[0-9]+(?:\.[0-9]+)?))\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets the options of a declaration without a WITH list.</summary>
    internal static SqlVectorOptions Default { get; } = new(VectorSearchMetric.Euclidean, DefaultLinks, DefaultConstruction, DefaultSearch, DefaultRecall, 0);

    /// <summary>Gets the SQL spelling of the metric.</summary>
    internal string MetricName => Metrics[(int)Metric];

    /// <summary>Reads the assignments of a WITH list.</summary>
    /// <param name="text">Text between the parentheses.</param>
    /// <returns>Validated options.</returns>
    /// <exception cref="FormatException">An option is unknown, repeated or outside its range.</exception>
    internal static SqlVectorOptions Parse(string text)
    {
        var options = Default;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in text.Split(','))
        {
            var match = Assignment.Match(part);
            var name = match.Groups["name"].Value;
            if (!match.Success || !names.Add(name))
            {
                throw new FormatException($"Invalid or repeated vector index option '{part.Trim()}'.");
            }

            options = options.With(name, match.Groups["value"].Value);
        }

        return options.Validate();
    }

    /// <summary>Binds a metric name.</summary>
    /// <param name="name">SQL or stored spelling.</param>
    /// <returns>The metric.</returns>
    /// <exception cref="FormatException">The metric is unknown.</exception>
    internal static VectorSearchMetric ParseMetric(string name)
    {
        var position = Array.FindIndex(Metrics, metric => metric.Equals(name, StringComparison.OrdinalIgnoreCase));
        return position < 0 ? throw new FormatException("metric requires 'l2', 'cosine' or 'inner_product'.") : (VectorSearchMetric)position;
    }

    /// <summary>Checks the range of each parameter.</summary>
    /// <returns>These options.</returns>
    /// <exception cref="FormatException">A parameter is outside its range.</exception>
    internal SqlVectorOptions Validate()
    {
        Require(Links is > 1 and <= MaximumLinks, "m requires an integer from 2 to 64.");
        Require(ConstructionBreadth >= Links && ConstructionBreadth <= MaximumBreadth, "ef_construction requires an integer from m to 65536.");
        Require(SearchBreadth is > 0 and <= MaximumBreadth, "ef_search requires an integer from 1 to 65536.");
        Require(Recall is > 0 and <= 1, "recall requires a number above 0 and at most 1.");
        return this;

        static void Require(bool valid, string message)
        {
            if (!valid)
            {
                throw new FormatException(message);
            }
        }
    }

    /// <summary>Writes every option, so that a stored declaration does not depend on later defaults.</summary>
    /// <returns>Text between the parentheses of a WITH list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"metric = '{MetricName}', m = {Links}, ef_construction = {ConstructionBreadth}, ef_search = {SearchBreadth}, recall = {Recall}, seed = {Seed}");

    /// <summary>Reads an integer option.</summary>
    /// <param name="name">Option name.</param>
    /// <param name="value">Option text.</param>
    /// <returns>The integer.</returns>
    /// <exception cref="FormatException">The text is not a 32-bit integer.</exception>
    private static int Integer(string name, string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : throw new FormatException($"{name} requires a nonnegative 32-bit integer.");

    /// <summary>Replaces one option.</summary>
    /// <param name="name">Option name.</param>
    /// <param name="value">Option text.</param>
    /// <returns>Changed options.</returns>
    /// <exception cref="FormatException">The option is unknown or malformed.</exception>
    private SqlVectorOptions With(string name, string value) => name.ToUpperInvariant() switch
    {
        "METRIC" => this with { Metric = ParseMetric(value) },
        "M" => this with { Links = Integer(name, value) },
        "EF_CONSTRUCTION" => this with { ConstructionBreadth = Integer(name, value) },
        "EF_SEARCH" => this with { SearchBreadth = Integer(name, value) },
        "SEED" => this with { Seed = Integer(name, value) },
        "RECALL" => this with
        {
            Recall = decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var recall) ? recall : throw new FormatException("recall requires a number."),
        },
        _ => throw new FormatException($"Unknown vector index option '{name}'."),
    };
}
