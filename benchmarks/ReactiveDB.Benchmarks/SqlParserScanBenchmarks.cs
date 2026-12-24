// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a table declaration and a nested aggregate probe with their former regex paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL command and aggregate recognition")]
public class SqlParserScanBenchmarks
{
    /// <summary>Recovery probe declaration.</summary>
    private const string Statement = "CREATE TABLE entries (id INTEGER PRIMARY KEY)";

    /// <summary>Non-aggregate projection with a quoted aggregate and a nested call.</summary>
    private const string Projection = "coalesce('count(value)', log10(abs(value)))";

    /// <summary>Previous matcher options.</summary>
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;

    /// <summary>Isolated declaration branch of the old command matcher.</summary>
    private static readonly Regex Declaration = new(
        @"\A\s*(?<create>CREATE)\s+(?:OR\s+(?<replace>REPLACE)\s+)?TABLE\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<table>\w+)"
        + @"(?:\s*\((?<definition>(?:[^';]|'(?:[^']|'')*')+)\)|\s+AS\s+(?<query>(?:[^';]|'(?:[^']|'')*')+))\s*;?\s*\z",
        Options,
        TimeSpan.FromSeconds(1));

    /// <summary>Former aggregate opening detector.</summary>
    private static readonly Regex Opening = new(
        """(?:"(?:[^"]|"")*")|'(?:[^']|'')*'|\b(?:grouping_id|grouping|percentile_cont|percentile_disc|""" + SqlGrammar.AggregateNames + @")\s*\(",
        Options,
        TimeSpan.FromSeconds(1));

    /// <summary>Checks equivalent results before collecting timings.</summary>
    /// <exception cref="InvalidOperationException">Parsers disagree.</exception>
    [GlobalSetup]
    public void Verify()
    {
        if (MatchDeclaration() != ScanDeclaration() || MatchReduction() != ScanReduction())
        {
            throw new InvalidOperationException("SQL parser benchmark mismatch.");
        }
    }

    /// <summary>Reads the table name and definition from match captures.</summary>
    /// <returns>Combined capture length.</returns>
    [Benchmark]
    public int MatchDeclaration()
    {
        var groups = Declaration.Match(Statement).Groups;
        return groups["table"].Value.Length + groups["definition"].Value.Length;
    }

    /// <summary>Reads the table name and definition from a single pass.</summary>
    /// <returns>Combined field length.</returns>
    [Benchmark]
    public int ScanDeclaration()
    {
        _ = SqlCreateTable.TryRead(Statement, out var result);
        return result.Name.Length + result.Source.Length;
    }

    /// <summary>Checks for an aggregate using regex enumeration.</summary>
    /// <returns>Whether group binding is required.</returns>
    [Benchmark]
    public bool MatchReduction()
    {
        foreach (var match in Opening.EnumerateMatches(Projection))
        {
            if (Projection[match.Index] is not ('\'' or '"'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks for an aggregate using span boundaries.</summary>
    /// <returns>Whether group binding is required.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ScanReduction() => SqlGrammar.HasReduction(Projection);
}
