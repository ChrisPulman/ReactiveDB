// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares bounded vector search with an exhaustive full sort.</summary>
public sealed class ExactVectorIndexDifferentialTests
{
    /// <summary>Number of components in each vector.</summary>
    private const int Dimension = 2;

    /// <summary>Limit larger than the corpus.</summary>
    private const int ExcessLimit = 20;

    /// <summary>Checks all metrics, filters, bounds, and extreme finite values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExhaustiveRanking()
    {
        float[][] vectors =
        [
            [1, 0], [0, 1], [-1, 0], [0, -1], [1, 0], [float.MaxValue, 0],
            [-float.MaxValue, 0], [float.Epsilon, 0], [-float.Epsilon, 0],
        ];
        var corpus = new KeyValuePair<int, float[]>[vectors.Length];
        for (var i = 0; i < vectors.Length; i++)
        {
            corpus[i] = new(i, vectors[i]);
        }

        float[][] queries = [[1, 0], [0, 1], [float.MaxValue, 0], [float.Epsilon, 0]];
        var index = new ExactVectorIndex<int>(corpus, Dimension);
        foreach (var metric in Enum.GetValues<VectorSearchMetric>())
        {
            foreach (var query in queries)
            {
                foreach (var filtered in new[] { false, true })
                {
                    foreach (var limit in new[] { 1, Dimension, corpus.Length, ExcessLimit })
                    {
                        await Compare(index, corpus, query, metric, filtered, limit);
                    }
                }
            }
        }
    }

    /// <summary>Compares one search to a complete sorted corpus.</summary>
    /// <param name="index">Index under test.</param>
    /// <param name="corpus">Input vectors.</param>
    /// <param name="query">Query vector.</param>
    /// <param name="metric">Metric.</param>
    /// <param name="filtered">Whether to retain only even keys.</param>
    /// <param name="limit">Maximum results.</param>
    /// <returns>Completion.</returns>
    private static async Task Compare(ExactVectorIndex<int> index, KeyValuePair<int, float[]>[] corpus, float[] query, VectorSearchMetric metric, bool filtered, int limit)
    {
        var expected = new List<(int Key, double Distance)>();
        foreach (var pair in corpus)
        {
            if (!filtered || (pair.Key % Dimension) == 0)
            {
                expected.Add((pair.Key, Distance(query, pair.Value, metric)));
            }
        }

        expected.Sort(static (a, b) => a.Distance.CompareTo(b.Distance) is var comparison && comparison != 0 ? comparison : a.Key.CompareTo(b.Key));
        var actual = index.Search(query, limit, metric, key => !filtered || (key % Dimension) == 0, CancellationToken.None);
        await Assert.That(actual.Length).IsEqualTo(Math.Min(limit, expected.Count));
        for (var i = 0; i < actual.Length; i++)
        {
            await Assert.That(actual[i].Key).IsEqualTo(expected[i].Key);
            await Assert.That(actual[i].Distance).IsEqualTo(expected[i].Distance);
        }
    }

    /// <summary>Computes an independent scalar distance for the full-sort oracle.</summary>
    /// <param name="query">Query vector.</param>
    /// <param name="candidate">Candidate vector.</param>
    /// <param name="metric">Distance metric.</param>
    /// <returns>Distance.</returns>
    private static double Distance(float[] query, float[] candidate, VectorSearchMetric metric)
    {
        var x = (double)query[0];
        var y = (double)query[1];
        var a = (double)candidate[0];
        var b = (double)candidate[1];
        var dot = (x * a) + (y * b);
        return metric switch
        {
            VectorSearchMetric.Euclidean => Math.Sqrt(((x - a) * (x - a)) + ((y - b) * (y - b))),
            VectorSearchMetric.InnerProduct => -dot,
            _ => 1 - Math.Clamp(dot / (Math.Sqrt((x * x) + (y * y)) * Math.Sqrt((a * a) + (b * b))), -1, 1),
        };
    }
}
