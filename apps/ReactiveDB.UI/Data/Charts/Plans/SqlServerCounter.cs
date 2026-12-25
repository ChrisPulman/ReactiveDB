// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Xml;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>What SQL Server measured in one step of a query. Several threads can work on a step.</summary>
/// <param name="Operation">Name that SQL Server uses.</param>
/// <param name="Rows">Returned rows of all threads.</param>
/// <param name="Read">Rows that a step read from a table, or null.</param>
/// <param name="Loops">How often the step ran.</param>
/// <param name="Milliseconds">Time of the slowest thread.</param>
/// <param name="IsOwnTime">Whether the time does not contain the inputs.</param>
internal sealed record SqlServerCounter(string Operation, double Rows, double? Read, double Loops, double Milliseconds, bool IsOwnTime)
{
    /// <summary>Distance between the numbers of the steps in a list and in the XML form, which does not count the statement and starts at zero.</summary>
    private const long First = 2;

    /// <summary>Reads the numbers of an XML plan.</summary>
    /// <param name="xml">Plan of STATISTICS XML.</param>
    /// <returns>Numbers by the identifier that the step has in the list of STATISTICS PROFILE.</returns>
    internal static Dictionary<long, SqlServerCounter> Parse(string xml)
    {
        var counters = new Dictionary<long, SqlServerCounter>();
        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text);
        var (id, operation) = (0L, string.Empty);
        while (reader.Read())
        {
            if (reader.NodeType is not XmlNodeType.Element)
            {
                continue;
            }

            if (reader.LocalName is "RelOp")
            {
                (id, operation) = ((long)(Number(reader, "NodeId") ?? 0) + First, reader.GetAttribute("PhysicalOp") ?? string.Empty);
            }
            else if (reader.LocalName is "RunTimeCountersPerThread")
            {
                // The numbers of a step come before its inputs.
                var thread = Thread(reader, operation);
                counters[id] = counters.TryGetValue(id, out var known) ? known.Add(thread) : thread;
            }
        }

        return counters;
    }

    /// <summary>Reads the numbers of one thread.</summary>
    /// <param name="reader">Reader at the numbers.</param>
    /// <param name="operation">Name of the step.</param>
    /// <returns>The numbers.</returns>
    private static SqlServerCounter Thread(XmlReader reader, string operation) => new(
        operation,
        Number(reader, "ActualRows") ?? 0,
        Number(reader, "ActualRowsRead"),
        Number(reader, "ActualExecutions") ?? 0,
        Number(reader, "ActualElapsedms") ?? 0,
        reader.GetAttribute("ActualExecutionMode") is "Batch");

    /// <summary>Reads a number.</summary>
    /// <param name="reader">Reader at an element.</param>
    /// <param name="name">Attribute.</param>
    /// <returns>The number, or null when the server does not report it.</returns>
    private static double? Number(XmlReader reader, string name) =>
        double.TryParse(reader.GetAttribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Adds another thread. A step that every thread runs once ran once as a whole.</summary>
    /// <param name="thread">Numbers of the thread.</param>
    /// <returns>The numbers of all threads.</returns>
    private SqlServerCounter Add(SqlServerCounter thread) => new(
        Operation,
        Rows + thread.Rows,
        Read is null && thread.Read is null ? null : (Read ?? 0) + (thread.Read ?? 0),
        Loops <= 1 && thread.Loops <= 1 ? Math.Max(Loops, thread.Loops) : Loops + thread.Loops,
        Math.Max(Milliseconds, thread.Milliseconds),
        IsOwnTime || thread.IsOwnTime);
}
