// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Requires a direct executable citation or an explicit review entry for each SQL subsection.</summary>
public sealed class SqlConformanceScopeTests
{
    /// <summary>Checks the R14 chapter set against the actual specification and the two inventories.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InventoryTracksSqlSubsections()
    {
        const int minimumSections = 73;
        var headings = new HashSet<string>(StringComparer.Ordinal);
        var required = RequiredSections(headings);
        await Assert.That(required.Count).IsGreaterThanOrEqualTo(minimumSections);
        var citations = Citations();
        foreach (var id in citations)
        {
            await Assert.That(headings.Contains(id)).IsTrue().Because(id);
        }

        foreach (var line in Read("R14-review.md"))
        {
            if (line.StartsWith("| §", StringComparison.Ordinal))
            {
                var id = line.Split('|')[1].Trim()[1..];
                await Assert.That(required.Contains(id)).IsTrue().Because(id);
                _ = citations.Add(id);
            }
        }

        required.ExceptWith(citations);
        await Assert.That(string.Join(", ", required)).IsEmpty();
    }

    /// <summary>Collects level-three specification headings and selects the SQL chapters.</summary>
    /// <param name="headings">Destination for all headings.</param>
    /// <returns>Sections assigned to the SQL review.</returns>
    private static HashSet<string> RequiredSections(HashSet<string> headings)
    {
        ArgumentNullException.ThrowIfNull(headings);
        const int headingStart = 4;
        HashSet<string> chapters = [with(StringComparer.Ordinal), "05", "06", "07", "08", "09", "15", "20", "23"];
        var required = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in Read("TechnicalSpecification.md"))
        {
            if (!line.StartsWith("### ", StringComparison.Ordinal))
            {
                continue;
            }

            var end = line.IndexOf(' ', headingStart);
            if (end <= headingStart)
            {
                continue;
            }

            var id = line[headingStart..end];
            _ = headings.Add(id);
            if (chapters.Contains(id.Split('.')[0]))
            {
                _ = required.Add(id);
            }
        }

        return required;
    }

    /// <summary>Looks only at the specification cell of an executable witness.</summary>
    /// <returns>Distinct cited identifiers.</returns>
    private static HashSet<string> Citations()
    {
        const int specificationCell = 2;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in Read("SqlConformance.md"))
        {
            if (!line.StartsWith("| SQL-", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var token in line.Split('|')[specificationCell].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.StartsWith('§'))
                {
                    _ = ids.Add(token[1..].TrimEnd(','));
                }
            }
        }

        return ids;
    }

    /// <summary>Reads the exact documents embedded in the test assembly.</summary>
    /// <param name="name">Manifest resource name.</param>
    /// <returns>Lines of the document.</returns>
    /// <exception cref="InvalidOperationException">The named document was not packaged.</exception>
    private static IEnumerable<string> Read(string name)
    {
        using var stream = typeof(SqlConformanceScopeTests).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing inventory resource {name}.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }
}
