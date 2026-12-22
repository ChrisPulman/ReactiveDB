// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared SQL metadata retained by application scalar readers.</summary>
public sealed class ApplicationScalarSchemaTests
{
    /// <summary>Callback result shared by each supported return type.</summary>
    private const int Value = 42;

    /// <summary>Binds supported CLR return types to exact SQL declarations.</summary>
    /// <param name="type">Registered CLR return type.</param>
    /// <param name="declaration">Expected SQL declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(typeof(int), "INTEGER")]
    [Arguments(typeof(long), "BIGINT")]
    [Arguments(typeof(double), "DOUBLE")]
    [Arguments(typeof(string), "VARCHAR")]
    [Arguments(typeof(decimal), "DECIMAL")]
    [Arguments(typeof(bool), "BOOLEAN")]
    public async Task SupportedTypesRetainDeclaration(Type type, string declaration)
    {
        var expected = Convert.ChangeType(Value, type, System.Globalization.CultureInfo.InvariantCulture);
        var function = new BoundScalarFunction([], type, (_, _) => expected, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        var reader = SqlApplicationScalar.Bind<int>(function, [], CancellationToken.None);
        await Assert.That(reader.Target).IsTypeOf<SqlDeclaredReader<int>>();
        await Assert.That(((SqlDeclaredReader<int>)reader.Target!).Declaration).IsEqualTo(declaration);
        await Assert.That(reader(0)).IsEqualTo(expected);
    }

    /// <summary>Rejects a registered object result without a supported SQL declaration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnsupportedReturnTypeIsRejected()
    {
        var function = new BoundScalarFunction([], typeof(object), static (_, _) => new object(), ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        await Assert.That(() => SqlApplicationScalar.Bind<int>(function, [], CancellationToken.None))
            .Throws<FormatException>().WithMessage("Unsupported scalar function return type.");
    }
}
