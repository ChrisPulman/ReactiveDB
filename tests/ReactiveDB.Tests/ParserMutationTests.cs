// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the SQL and CSV parsers with small, reproducible mutations of ordinary inputs.</summary>
public sealed class ParserMutationTests
{
    /// <summary>Number of mutations evaluated for each parser.</summary>
    private const int CaseCount = 128;

    /// <summary>Maximum edits applied to one input.</summary>
    private const int MaxEdits = 4;

    /// <summary>Watchdog for each corpus, in milliseconds.</summary>
    private const int CorpusTimeout = TestHangGuard.Milliseconds;

    /// <summary>Parses statements without binding or executing the generated SQL.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task SqlAcceptsOrRejectsMutations(CancellationToken token)
    {
        const uint seed = 41_839;
        string[] corpus =
        [
            "SELECT name FROM items WHERE id = 1",
            "SELECT 'two words' AS label FROM items",
            "SELECT /* label */ name FROM items ORDER BY name",
            "SELECT name, id FROM items LIMIT 2;",
        ];
        var accepted = 0;
        var rejected = 0;
        foreach (var input in Mutations(seed, corpus, "a1 '\"(),;/*-\r\n"))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                _ = SqlGrammar.Parse(input);
                accepted++;
            }
            catch (FormatException)
            {
                rejected++;
            }
        }

        token.ThrowIfCancellationRequested();
        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Consumes all records or observes a documented malformed-quoting error.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task CsvAcceptsOrRejectsMutations(CancellationToken token)
    {
        const uint seed = 59_221;
        string[] corpus =
        [
            "name,value\r\nalpha,1\r\nbeta,2",
            ",\"\",trailing,\n",
            "\"a,b\",\"escaped \"\"quote\"\"\"\r\n",
            "\"two\r\nlines\",text",
        ];
        var accepted = 0;
        var rejected = 0;
        foreach (var input in Mutations(seed, corpus, "a1 ,\"\r\n"))
        {
            token.ThrowIfCancellationRequested();
            using var reader = new StringReader(input);
            var rows = 0;
            try
            {
                await foreach (var _ in Csv.ReadAsync(reader, token))
                {
                    rows++;
                    await Assert.That(rows).IsLessThanOrEqualTo(input.Length);
                }

                accepted++;
            }
            catch (FormatException)
            {
                rejected++;
            }
        }

        token.ThrowIfCancellationRequested();
        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Applies deterministic insertions, deletions and replacements.</summary>
    /// <param name="state">The generator seed.</param>
    /// <param name="corpus">The starting inputs.</param>
    /// <param name="alphabet">The set of characters to insert.</param>
    /// <returns>The finite mutant corpus.</returns>
    private static IEnumerable<string> Mutations(uint state, string[] corpus, string alphabet)
    {
        const int mutationKinds = 3;
        for (var index = 0; index < CaseCount; index++)
        {
            var text = corpus[index % corpus.Length];
            var edits = 1 + Next(ref state, MaxEdits);
            for (var edit = 0; edit < edits; edit++)
            {
                var position = Next(ref state, text.Length + 1);
                var operation = Next(ref state, mutationKinds);
                if (position < text.Length && operation != 0)
                {
                    text = text.Remove(position, 1);
                }

                if (operation != 1)
                {
                    text = text.Insert(position, alphabet[Next(ref state, alphabet.Length)].ToString());
                }
            }

            yield return text;
        }
    }

    /// <summary>Advances the fixed generator independently of framework random implementations.</summary>
    /// <param name="state">Current generator state.</param>
    /// <param name="bound">Exclusive upper bound.</param>
    /// <returns>The next bounded value.</returns>
    private static int Next(ref uint state, int bound)
    {
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        state = unchecked((state * multiplier) + increment);
        return (int)((state >> 8) % (uint)bound);
    }
}
