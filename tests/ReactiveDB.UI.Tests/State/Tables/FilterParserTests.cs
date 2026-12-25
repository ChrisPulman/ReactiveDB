// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.State.Tables;

/// <summary>Checks how typed conditions are understood and described.</summary>
public sealed class FilterParserTests
{
    /// <summary>Name of the column.</summary>
    private const string Column = "value";

    /// <summary>Texts become typed values, a day covers all of its times, open ends are possible, and the chip is a sentence.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="inputs">Typed texts separated by vertical bars.</param>
    /// <param name="expected">Comparison and values that the source evaluates.</param>
    /// <param name="sentence">Text of the chip.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("INTEGER", "Equal", "5", "Equal Int32 5", "value is 5")]
    [Arguments("INTEGER", "Between", "5|", "Between Int32 5, null", "value is at least 5")]
    [Arguments("INTEGER", "Between", "|7", "Between null, Int32 7", "value is at most 7")]
    [Arguments("INTEGER", "OneOf", "1|2|3|4|5", "OneOf Int32 1, Int32 2, Int32 3, Int32 4, Int32 5", "value is one of 1, 2, 3 and 2 more")]
    [Arguments("VARCHAR(3)", "Equal", "longer", "Equal String longer", "value is longer")]
    [Arguments("VARCHAR", "Contains", " a ", "Contains String  a ", "value contains  a")]
    [Arguments("DATE", "Less", "2024-02-03", "Less DateOnly 02/03/2024", "value is before 2024-02-03")]
    [Arguments("TIMESTAMP", "Equal", "2024-02-03", "Between DateTime 02/03/2024 00:00:00, DateTime 02/03/2024 23:59:59", "value is 2024-02-03")]
    [Arguments("TIMESTAMP", "Greater", "2024-02-03", "Greater DateTime 02/03/2024 23:59:59", "value is after 2024-02-03")]
    [Arguments("TIMESTAMP", "Greater", "2024-02-03 10:00", "Greater DateTime 02/03/2024 10:00:00", "value is after 2024-02-03 10:00")]
    [Arguments("BOOLEAN", "Equal", "true", "Equal Boolean True", "value is true")]
    [Arguments("INTEGER", "IsEmpty", "", "IsEmpty ", "value is empty")]
    [Arguments("VARCHAR", "IsEmpty", "", "IsEmpty String ", "value is empty")]
    public async Task TextsBecomeConditions(string type, string comparison, string inputs, string expected, string sentence)
    {
        var column = new ColumnModel(Column, type);
        var format = ColumnFormats.For(null, type);
        var (condition, error, _) = FilterParser.Parse(column, format, Enum.Parse<FilterOperator>(comparison), inputs.Split('|'));
        await Assert.That(error).IsNull();
        var filter = condition!.Filter;
        var values = TestRows.Generate(filter.Values.Count, ", ", index => Text(filter.Values[index]));
        await Assert.That($"{filter.Operator} {values}").IsEqualTo(expected);
        await Assert.That(FilterText.Describe(condition, format)).IsEqualTo(sentence);
    }

    /// <summary>Texts that do not suit the column are explained, with the position of the input.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="inputs">Typed texts separated by vertical bars.</param>
    /// <param name="message">Start of the explanation.</param>
    /// <param name="position">Input to correct.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("INTEGER", "Equal", "many", "Enter a whole number", 0)]
    [Arguments("INTEGER", "Between", "1|many", "Enter a whole number", 1)]
    [Arguments("INTEGER", "Between", "|", "Enter a value.", 0)]
    [Arguments("VARCHAR", "Contains", "", "Enter a value.", 0)]
    [Arguments("DATE", "Equal", "2024-13-01", "Enter a date", 0)]
    public async Task WrongTextsAreExplained(string type, string comparison, string inputs, string message, int position)
    {
        var (condition, error, input) = FilterParser.Parse(new(Column, type), ColumnFormats.For(null, type), Enum.Parse<FilterOperator>(comparison), inputs.Split('|'));
        await Assert.That(condition).IsNull();
        await Assert.That(error).StartsWith(message);
        await Assert.That(input).IsEqualTo(position);
    }

    /// <summary>Every offered comparison has a name and accepts the texts of its inputs.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="text">Text of the type.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("INTEGER", "1")]
    [Arguments("DOUBLE", "1.5")]
    [Arguments("DECIMAL(10,2)", "1.5")]
    [Arguments("VARCHAR", "a")]
    [Arguments("BOOLEAN", "false")]
    [Arguments("DATE", "2024-02-03")]
    [Arguments("TIME", "10:00")]
    [Arguments("TIMESTAMP", "2024-02-03 10:00")]
    [Arguments("UUID", "6f9619ff-8b86-d011-b42d-00cf4fc964ff")]
    [Arguments("BLOB", "")]
    [Arguments("JSON", "{}")]
    public async Task OfferedComparisonsWork(string type, string text)
    {
        var format = ColumnFormats.For(null, type);
        var names = new HashSet<string>();
        foreach (var comparison in FilterText.Operators(format, false))
        {
            var inputs = new string[FilterText.Inputs(comparison)];
            Array.Fill(inputs, text);
            var (condition, error, _) = FilterParser.Parse(new(Column, type), format, comparison, inputs);
            await Assert.That(error).IsNull().Because(comparison.ToString());
            await Assert.That(condition!.Operator).IsEqualTo(comparison);
            await Assert.That(names.Add(FilterText.Name(comparison, format.Kind))).IsTrue();
        }

        await Assert.That(names.Count).IsGreaterThan(1);
    }

    /// <summary>Names the type and value of an argument.</summary>
    /// <param name="value">Argument.</param>
    /// <returns>The text.</returns>
    private static string Text(object? value) => value is null ? "null" : FormattableString.Invariant($"{value.GetType().Name} {value}");
}
