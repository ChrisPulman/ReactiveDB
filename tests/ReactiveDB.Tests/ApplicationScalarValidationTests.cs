// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of application scalar factory registrations and invocation results.</summary>
public sealed class ApplicationScalarValidationTests
{
    /// <summary>Valid SQL function identifier.</summary>
    private const string Name = "app_validate";

    /// <summary>Version of the test extension.</summary>
    private const string ExtensionVersion = "1.0.0";

    /// <summary>Unsupported value for scalar policies.</summary>
    private const int InvalidPolicy = -1;

    /// <summary>Rejects invalid identifiers on the span callback factory.</summary>
    /// <param name="name">Invalid function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("native")]
    [Arguments("app_")]
    [Arguments("app_bad-name")]
    [Arguments("app_é")]
    public async Task InvalidNames(string name) =>
        await Assert.That(() => ApplicationScalarFunction.Create(name, [typeof(int)], typeof(int), static (values, _) => values[0])).Throws<ArgumentException>();

    /// <summary>Rejects null declarations, callbacks, and types outside the portable scalar set.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArgumentsAndTypes()
    {
        await Assert.That(static () => ApplicationScalarFunction.Create(null!, [], typeof(int), static (_, _) => 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, null!, typeof(int), static (_, _) => 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [], null!, static (_, _) => 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [null!], typeof(int), static (_, _) => 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [], typeof(int), null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [typeof(object)], typeof(int), static (_, _) => 1)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [typeof(int?)], typeof(int), static (_, _) => 1)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [], typeof(object), static (_, _) => 1)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [], typeof(int?), static (_, _) => 1)).Throws<ArgumentException>();
    }

    /// <summary>Rejects unknown null handling and volatility values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidPolicies()
    {
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [], typeof(int), static (_, _) => 1, (ScalarNullHandling)InvalidPolicy)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, [], typeof(int), static (_, _) => 1, ScalarNullHandling.Strict, (ScalarVolatility)InvalidPolicy))
            .Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, static () => 1, (ScalarVolatility)InvalidPolicy)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int>(Name, static value => value, (ScalarVolatility)InvalidPolicy)).Throws<ArgumentException>();
    }

    /// <summary>Checks null callbacks and unsupported types on typed factory overloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedFactoryGuards()
    {
        await Assert.That(static () => ApplicationScalarFunction.Create<int>(Name, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int, int>(Name, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int, int, int>(Name, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create(Name, static () => new object())).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, object, int>(Name, static (_, _) => 1)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int, object, int>(Name, static (_, _, _) => 1)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int, int, int?>(Name, static (_, _, _) => 1)).Throws<ArgumentException>();
    }

    /// <summary>Rejects callbacks returning a different boxed type through public SQL execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidCallbackResult()
    {
        var function = ApplicationScalarFunction.Create(Name, [typeof(int)], typeof(int), static (_, _) => "wrong");
        var database = new Database([new("validation", ExtensionVersion, [function])]);
        _ = await database.ExecuteSqlAsync("LOAD validation", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_validate(1)", CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }
}
