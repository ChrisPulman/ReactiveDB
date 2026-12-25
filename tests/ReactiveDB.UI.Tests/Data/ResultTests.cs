// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks result storage, formatting and schema inference.</summary>
public sealed class ResultTests
{
    /// <summary>Rows written while another thread reads.</summary>
    private const int ManyRows = 20_000;

    /// <summary>Two bytes with distinct hexadecimal digits.</summary>
    private static readonly byte[] Bytes = [1, byte.MaxValue];

    /// <summary>A list with several kinds of values.</summary>
    private static readonly object?[] List = [1, "x", null];

    /// <summary>A reader can consume rows while they are produced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BufferPublishesCompleteRows()
    {
        var buffer = new ResultBuffer(new());
        var writer = Task.Run(() =>
        {
            for (var index = 0; index < ManyRows; index++)
            {
                buffer.Add([index]);
            }
        });
        long difference = 0;
        for (var read = 0; read < ManyRows;)
        {
            while (read < buffer.Count)
            {
                difference += (int)buffer.Cell(read, 0)! - read;
                read++;
            }
        }

        await writer;
        await Assert.That(difference).IsEqualTo(0);
        await Assert.That(buffer.Cell(0, 1)).IsNull();
        await Assert.That(() => buffer.Row(ManyRows)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Documents with different fields keep every value under its name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IrregularRowsExtendColumns()
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["a"] = "a1", ["b"] = "b1" },
            new Dictionary<string, object?> { ["b"] = "b2", ["c"] = "c2" },
        ];
        var result = ResultSet.FromNamed(rows.ToAsyncEnumerable(), CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(result.Rows)).IsEqualTo("a1|b1;NULL|b2|c2");
        await Assert.That(string.Join(',', result.Columns.Current)).IsEqualTo("a,b,c");
    }

    /// <summary>Values use sortable, culture-independent text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsValues()
    {
        await Assert.That(CellText.Format(double.Pi)).StartsWith("3.14");
        await Assert.That(CellText.Format(Bytes)).IsEqualTo("0x01FF");
        await Assert.That(CellText.Format(DateTime.UnixEpoch)).IsEqualTo("1970-01-01");
        await Assert.That(CellText.Format(List)).IsEqualTo("[1, \"x\", null]");
        await Assert.That(CellText.Preview("a\nb")).IsEqualTo("a b");
        await Assert.That(CellText.Preview(new string('x', CellText.DisplayLength + 1)).Length).IsEqualTo(CellText.DisplayLength + 1);
        await Assert.That(CellText.IsNumeric(decimal.One)).IsTrue();
        await Assert.That(CellText.IsNumeric("1")).IsFalse();
    }

    /// <summary>Mixed numbers widen, mixed kinds become text and late mismatches name their location.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InfersTypes()
    {
        var shape = await RowShape.InferAsync(SessionReader.Rows("n,t,e", "1|1|NULL;2.5|x|NULL"), CancellationToken.None);
        await Assert.That(shape.Types[0]).IsEqualTo(typeof(double));
        await Assert.That(shape.Types[1]).IsEqualTo(typeof(string));
        await Assert.That(shape.Types[2]).IsEqualTo(typeof(string));
        await Assert.That(await SessionReader.TextAsync(shape.Rows)).IsEqualTo("1|1|NULL;2.5|x|NULL");

        object?[][] late = [.. Enumerable.Repeat<object?[]>([1], RowShape.SampleRows), ["late"]];
        var mismatch = await RowShape.InferAsync(SessionReader.Rows("n", late), CancellationToken.None);
        var error = await Assert.That(() => SessionReader.TextAsync(mismatch.Rows)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("Row 1,025, column 'n'");
    }

    /// <summary>Generated names are distinct simple identifiers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreatesSimpleNames()
    {
        await Assert.That(string.Join(',', SqlName.SimpleAll(["First name", "First-name", "2nd", "select", string.Empty, "é"]))).IsEqualTo("First_name,First_name_2,_2nd,_select,column5,column6");
        await Assert.That(SqlName.IsSimple("a_1")).IsTrue();
        await Assert.That(SqlName.IsSimple("a b")).IsFalse();
        await Assert.That(SqlName.Quote("a]b", '[', ']')).IsEqualTo("[a]]b]");
    }
}
