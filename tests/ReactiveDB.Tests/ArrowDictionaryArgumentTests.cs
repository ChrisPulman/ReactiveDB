// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies dictionary encoding argument validation for IPC writers.</summary>
public sealed class ArrowDictionaryArgumentTests
{
    /// <summary>Expected encoding parameter name.</summary>
    private const string EncodingParameter = "encoding";

    /// <summary>Input column name.</summary>
    private const string Value = "value";

    /// <summary>First visible row.</summary>
    private const int FirstRow = 0;

    /// <summary>Input integer value.</summary>
    private const int RowValue = 1;

    /// <summary>Number of visible rows.</summary>
    private const int RowCount = 1;

    /// <summary>Rejects null encoding before validating rows or destination.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <param name="nullRows">Whether the rows argument is also null.</param>
    /// <param name="unwritable">Whether the destination is also unwritable.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, true)]
    public async Task RowsRejectNullEncoding(bool file, bool nullRows, bool unwritable)
    {
        var rows = nullRows ? null! : Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = new Dictionary<string, Type> { [Value] = typeof(int) };
        await using var destination = CreateDestination(unwritable);
        var error = await Assert.That(async () =>
        {
            if (file)
            {
                await ArrowIpc.WriteDictionaryFileAsync(rows, schema, null!, destination, CancellationToken.None);
            }
            else
            {
                await ArrowIpc.WriteDictionaryStreamAsync(rows, schema, null!, destination, CancellationToken.None);
            }
        }).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo(EncodingParameter);
    }

    /// <summary>Rejects null encoding in descriptor overloads before validating rows or destination.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <param name="nullRows">Whether the rows argument is also null.</param>
    /// <param name="unwritable">Whether the destination is also unwritable.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, true)]
    public async Task DecimalRowsRejectNullEncoding(bool file, bool nullRows, bool unwritable)
    {
        var rows = nullRows ? null! : Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = new Dictionary<string, Type> { [Value] = typeof(int) };
        var decimalTypes = new Dictionary<string, ArrowDecimalType>();
        await using var destination = CreateDestination(unwritable);
        var error = await Assert.That(async () =>
        {
            if (file)
            {
                await ArrowIpc.WriteDictionaryFileAsync(rows, schema, decimalTypes, null!, destination, CancellationToken.None);
            }
            else
            {
                await ArrowIpc.WriteDictionaryStreamAsync(rows, schema, decimalTypes, null!, destination, CancellationToken.None);
            }
        }).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo(EncodingParameter);
    }

    /// <summary>Rejects null encoding before validating a managed batch or destination.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <param name="nullBatch">Whether the batch argument is also null.</param>
    /// <param name="unwritable">Whether the destination is also unwritable.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, true)]
    public async Task BatchRejectsNullEncoding(bool file, bool nullBatch, bool unwritable)
    {
        var batch = nullBatch ? null! : new ArrowManagedBatch([new(Value, false, sizeof(int), true, false)], [[RowValue]], FirstRow, RowCount);
        await using var destination = CreateDestination(unwritable);
        var error = await Assert.That(async () =>
        {
            if (file)
            {
                await ArrowIpc.WriteDictionaryFileAsync(batch, null!, destination, CancellationToken.None);
            }
            else
            {
                await ArrowIpc.WriteDictionaryStreamAsync(batch, null!, destination, CancellationToken.None);
            }
        }).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo(EncodingParameter);
    }

    /// <summary>Descriptor overloads check the descriptor map before encoding.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecimalTypesAreRequiredBeforeEncoding(bool file)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = new Dictionary<string, Type> { [Value] = typeof(int) };
        await using var destination = new MemoryStream();
        var error = await Assert.That(async () =>
        {
            if (file)
            {
                await ArrowIpc.WriteDictionaryFileAsync(rows, schema, null!, null!, destination, CancellationToken.None);
            }
            else
            {
                await ArrowIpc.WriteDictionaryStreamAsync(rows, schema, null!, null!, destination, CancellationToken.None);
            }
        }).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo("decimalTypes");
    }

    /// <summary>Creates a destination with the requested write capability.</summary>
    /// <param name="unwritable">Whether the destination should be read-only.</param>
    /// <returns>Destination stream.</returns>
    private static MemoryStream CreateDestination(bool unwritable) =>
        unwritable ? new MemoryStream([], false) : new MemoryStream();
}
