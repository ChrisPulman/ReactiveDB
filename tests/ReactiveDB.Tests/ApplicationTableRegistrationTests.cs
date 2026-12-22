// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks application table registration validation and immutable metadata.</summary>
public sealed class ApplicationTableRegistrationTests
{
    /// <summary>Valid function name.</summary>
    private const string FunctionName = "app_readings";

    /// <summary>Valid output column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Nonzero row estimate.</summary>
    private const long RowEstimate = 42;

    /// <summary>A reader that returns no batches.</summary>
    private static readonly ApplicationTableReader EmptyReader = static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable();

    /// <summary>Registration snapshots argument and schema arrays and exposes read-only metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataIsIndependentAndReadOnly()
    {
        Type[] types = [typeof(int), typeof(string)];
        ApplicationTableColumn[] columns = [new("id", typeof(int)), new("text", typeof(string))];
        var function = new ApplicationTableFunction(FunctionName, types, columns, EmptyReader);
        types[0] = typeof(long);
        columns[0] = new("changed", typeof(long));
        await Assert.That(function.Name).IsEqualTo(FunctionName);
        await Assert.That(function.ArgumentTypes[0]).IsEqualTo(typeof(int));
        await Assert.That(function.Columns[0].Name).IsEqualTo("id");
        await Assert.That(function.Columns[0].Type).IsEqualTo(typeof(int));
        await Assert.That(function.EnablePushdown).IsTrue();
        await Assert.That(function.EstimatedRows).IsNull();
        await Assert.That(() => ((IList<Type>)function.ArgumentTypes)[0] = typeof(long)).Throws<NotSupportedException>();
        await Assert.That(() => ((IList<ApplicationTableColumn>)function.Columns)[0] = new("other", typeof(long))).Throws<NotSupportedException>();

        var configured = new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int))], EmptyReader) { EnablePushdown = false, EstimatedRows = RowEstimate };
        await Assert.That(configured.EnablePushdown).IsFalse();
        await Assert.That(configured.EstimatedRows).IsEqualTo(RowEstimate);
        var emptyEstimate = new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int))], EmptyReader) { EstimatedRows = 0 };
        await Assert.That(emptyEstimate.EstimatedRows).IsEqualTo(0L);
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int))], EmptyReader) { EstimatedRows = -1 }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Only portable primitive CLR types are allowed in arguments and columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesDeclaredTypes()
    {
        Type[] supported = [typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(bool), typeof(string)];
        foreach (var type in supported)
        {
            var function = new ApplicationTableFunction(FunctionName, [type], [new(ValueColumn, type)], EmptyReader);
            await Assert.That(function.ArgumentTypes[0]).IsEqualTo(type);
            await Assert.That(function.Columns[0].Type).IsEqualTo(type);
        }

        Type[] invalid = [typeof(object), typeof(float), typeof(int?), typeof(void), typeof(List<>)];
        foreach (var type in invalid)
        {
            await Assert.That(() => new ApplicationTableFunction(FunctionName, [type], [new(ValueColumn, typeof(int))], EmptyReader)).Throws<ArgumentException>();
            await Assert.That(() => new ApplicationTableFunction(FunctionName, [], [new(ValueColumn, type)], EmptyReader)).Throws<ArgumentException>();
        }

        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [null!], [new(ValueColumn, typeof(int))], EmptyReader)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [new(ValueColumn, null!)], EmptyReader)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects invalid function or column names, duplicates and missing required inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesNamesAndSchema()
    {
        foreach (var name in new[] { string.Empty, " ", "other", "app_", "app_bad-name", "app_é", "1app_name" })
        {
            await Assert.That(() => new ApplicationTableFunction(name, [], [new(ValueColumn, typeof(int))], EmptyReader)).Throws<ArgumentException>();
        }

        foreach (var name in new[] { string.Empty, " ", "1value", "bad-name", "é" })
        {
            await Assert.That(() => new ApplicationTableFunction(FunctionName, [], [new(name, typeof(int))], EmptyReader)).Throws<ArgumentException>();
        }

        await Assert.That(static () => new ApplicationTableFunction(null!, [], [new("id", typeof(int))], EmptyReader)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, null!, [new("id", typeof(int))], EmptyReader)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], null!, EmptyReader)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int))], null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [], EmptyReader)).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [null!], EmptyReader)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int)), new("ID", typeof(string))], EmptyReader)).Throws<ArgumentException>();
        var valid = new ApplicationTableFunction("APP_Test_1", [], [new("_value1", typeof(int))], EmptyReader);
        await Assert.That(valid.Name).IsEqualTo("APP_Test_1");
        await Assert.That(valid.Columns[0].Name).IsEqualTo("_value1");
    }
}
