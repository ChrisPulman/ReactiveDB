// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks immutable exact scalar dispatch.</summary>
public sealed class ScalarDispatchRegistryTests
{
    /// <summary>Export identifier.</summary>
    private const string ExportName = "export";

    /// <summary>Numeric parameter identifier.</summary>
    private const string NumberName = "number";

    /// <summary>Value parameter identifier.</summary>
    private const string ValueName = "value";

    /// <summary>Incorrect argument type marker.</summary>
    private const string WrongType = "wrong";

    /// <summary>Checks named alignment, defaults, null ambiguity and immutable replacement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Dispatch()
    {
        const int value = 7;
        var function = new BoundScalarFunction([typeof(int), typeof(string)], typeof(string), static (args, _) => $"{args[0]}:{args[1]}", ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        var entry = new ScalarDispatchRegistry.Entry(ExportName, function, [NumberName, "text"], ["default"]);
        var empty = new ScalarDispatchRegistry([]);
        var first = empty.Register([entry], false);
        await Assert.That(first.Invoke("EXPORT", [value], [null], CancellationToken.None)).IsEqualTo("7:default");
        await Assert.That(first.Invoke(ExportName, ["named", value], ["text", NumberName], CancellationToken.None)).IsEqualTo("7:named");
        await Assert.That(first.Invoke(ExportName, [null], [null], CancellationToken.None)).IsNull();
        var replacement = new ScalarDispatchRegistry.Entry(
            ExportName,
            new BoundScalarFunction([typeof(int), typeof(string)], typeof(string), static (_, _) => "new", ScalarNullHandling.Strict, ScalarVolatility.Immutable),
            [NumberName, "text"],
            ["default"]);
        var second = first.Register([replacement], true);
        await Assert.That(second.Invoke(ExportName, [value], [null], CancellationToken.None)).IsEqualTo("new");
        await Assert.That(first.Invoke(ExportName, [value], [null], CancellationToken.None)).IsEqualTo("7:default");
        await Assert.That(() => empty.Invoke(ExportName, [value], [null], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Register([entry], false)).Throws<ArgumentException>();
        await Assert.That(() => empty.Register([entry, entry], true)).Throws<ArgumentException>();
        await Assert.That(() => new ScalarDispatchRegistry([entry]).Register([entry], true)).Throws<ArgumentException>();
        await Assert.That(() => empty.Register(null!, false)).Throws<ArgumentNullException>();
        await Assert.That(() => empty.Register([null!], false)).Throws<ArgumentNullException>();
        var text = new ScalarDispatchRegistry.Entry(
            ExportName,
            new BoundScalarFunction([typeof(string)], typeof(string), static (args, _) => args[0], ScalarNullHandling.CalledOnNull, ScalarVolatility.Volatile),
            [ValueName],
            []);
        var overloads = first.Register([text], false);
        await Assert.That(overloads.Invoke(ExportName, ["hello"], [null], CancellationToken.None)).IsEqualTo("hello");
        await Assert.That(() => overloads.Invoke(ExportName, [null], [null], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [value, "x"], ["missing", null], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [value, "x"], [NumberName, null], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [value, value], [NumberName, NumberName], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [value, "x", "extra"], [null, null, null], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [WrongType], [null], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [], [], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, [value], [], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(null!, [], [], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => first.Invoke(" ", [], [], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => first.Invoke(ExportName, null!, [], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => first.Invoke(ExportName, [], null!, CancellationToken.None)).Throws<ArgumentNullException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(() => first.Invoke(ExportName, [value], [null], canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks signature validation and defensive copies.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        const int value = 7;
        var function = new BoundScalarFunction([typeof(int)], typeof(int), static (args, _) => args[0], ScalarNullHandling.CalledOnNull, ScalarVolatility.Immutable);
        await Assert.That(static () => new ScalarDispatchRegistry(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ScalarDispatchRegistry([null!])).Throws<ArgumentException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry(null!, function, [ValueName], [])).Throws<ArgumentNullException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry(" ", function, [ValueName], [])).Throws<ArgumentException>();
        await Assert.That(static () => new ScalarDispatchRegistry.Entry("f", null!, [ValueName], [])).Throws<ArgumentNullException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", function, null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", function, [ValueName], null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", function, [], [])).Throws<ArgumentException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", function, [ValueName], [value, value])).Throws<ArgumentException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", function, [" "], [])).Throws<ArgumentException>();
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", function, [ValueName], [WrongType])).Throws<ArgumentException>();
        var pair = new BoundScalarFunction([typeof(int), typeof(int)], typeof(int), static (args, _) => args[0], ScalarNullHandling.CalledOnNull, ScalarVolatility.Immutable);
        await Assert.That(() => new ScalarDispatchRegistry.Entry("f", pair, ["x", "X"], [])).Throws<ArgumentException>();
        string[] parameters = [ValueName];
        object?[] defaults = [value];
        var entry = new ScalarDispatchRegistry.Entry("f", function, parameters, defaults);
        parameters[0] = "mutated";
        defaults[0] = WrongType;
        var registry = new ScalarDispatchRegistry([]).Register([entry], false);
        await Assert.That(registry.Invoke("f", [], [], CancellationToken.None)).IsEqualTo(value);
        await Assert.That(registry.Invoke("f", [value], ["VALUE"], CancellationToken.None)).IsEqualTo(value);
        var nullDefault = new ScalarDispatchRegistry.Entry("g", function, [ValueName], [null]);
        await Assert.That(registry.Register([nullDefault], false).Invoke("g", [], [], CancellationToken.None)).IsNull();
        var otherArity = new ScalarDispatchRegistry.Entry("f", pair, ["first", "second"], []);
        await Assert.That(entry.SameSignature(otherArity)).IsFalse();
    }
}
