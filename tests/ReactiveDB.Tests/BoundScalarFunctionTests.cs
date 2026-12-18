// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct scalar binding without SQL dispatch.</summary>
public sealed class BoundScalarFunctionTests
{
    /// <summary>Sentinel sensitive callback text.</summary>
    private const string Secret = "secret";

    /// <summary>Checks null policies, invocation counts, metadata and argument isolation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Execution()
    {
        const int answer = 42;
        const int secondInvocation = 2;
        var calls = 0;
        Type[] types = [typeof(int), typeof(string)];
        var strict = new BoundScalarFunction(types, typeof(int), (_, _) => ++calls, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        types[0] = typeof(string);
        await Assert.That(strict.ArgumentTypes[0]).IsEqualTo(typeof(int));
        await Assert.That(strict.ReturnType).IsEqualTo(typeof(int));
        await Assert.That(strict.NullHandling).IsEqualTo(ScalarNullHandling.Strict);
        await Assert.That(strict.Volatility).IsEqualTo(ScalarVolatility.Immutable);
        await Assert.That(strict.Invoke([answer, null], CancellationToken.None)).IsNull();
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(strict.Invoke([answer, "ok"], CancellationToken.None)).IsEqualTo(1);
        await Assert.That(strict.Invoke([answer, "ok"], CancellationToken.None)).IsEqualTo(secondInvocation);
        foreach (var volatility in new[] { ScalarVolatility.Stable, ScalarVolatility.Volatile })
        {
            var special = new BoundScalarFunction(
                [typeof(string)],
                typeof(int),
                (values, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    values[0] = "changed";
                    return ++calls;
                },
                ScalarNullHandling.CalledOnNull,
                volatility);
            object?[] arguments = [null];
            await Assert.That(special.Volatility).IsEqualTo(volatility);
            var expected = calls + 1;
            await Assert.That(special.Invoke(arguments, CancellationToken.None)).IsEqualTo(expected);
            await Assert.That(arguments[0]).IsNull();
        }

        var empty = new BoundScalarFunction([], typeof(string), static (_, _) => null, ScalarNullHandling.CalledOnNull, ScalarVolatility.Volatile);
        await Assert.That(empty.Invoke([], CancellationToken.None)).IsNull();
    }

    /// <summary>Checks all malformed declarations and enum policies.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclarationValidation()
    {
        await Assert.That(static () => new BoundScalarFunction(null!, typeof(int), static (_, _) => 0, ScalarNullHandling.Strict, ScalarVolatility.Immutable)).Throws<ArgumentNullException>();
        await Assert.That(static () => new BoundScalarFunction([], typeof(int), null!, ScalarNullHandling.Strict, ScalarVolatility.Immutable)).Throws<ArgumentNullException>();
        await Assert.That(static () => new BoundScalarFunction([], null!, static (_, _) => 0, ScalarNullHandling.Strict, ScalarVolatility.Immutable)).Throws<ArgumentNullException>();
        await Assert.That(static () => new BoundScalarFunction([null!], typeof(int), static (_, _) => 0, ScalarNullHandling.Strict, ScalarVolatility.Immutable)).Throws<ArgumentNullException>();
        const int invalidPolicy = -1;
        await Assert.That(static () => new BoundScalarFunction([], typeof(int), static (_, _) => 0, (ScalarNullHandling)invalidPolicy, ScalarVolatility.Immutable)).Throws<ArgumentException>();
        await Assert.That(static () => new BoundScalarFunction([], typeof(int), static (_, _) => 0, ScalarNullHandling.Strict, (ScalarVolatility)invalidPolicy)).Throws<ArgumentException>();
        foreach (var type in new[] { typeof(void), typeof(int).MakeByRefType(), typeof(int).MakePointerType(), typeof(Span<int>), typeof(List<>), typeof(int?) })
        {
            await Assert.That(() => new BoundScalarFunction([type], typeof(int), static (_, _) => 0, ScalarNullHandling.Strict, ScalarVolatility.Immutable)).Throws<ArgumentException>();
            await Assert.That(() => new BoundScalarFunction([], type, static (_, _) => 0, ScalarNullHandling.Strict, ScalarVolatility.Immutable)).Throws<ArgumentException>();
        }
    }

    /// <summary>Checks arity, exact runtime types, and validation beyond null arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvocationValidation()
    {
        var calls = 0;
        var bound = new BoundScalarFunction([typeof(int), typeof(string)], typeof(int), (_, _) => ++calls, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        await Assert.That(() => bound.Invoke(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => bound.Invoke([], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => bound.Invoke([null, 0], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => bound.Invoke([0L, Secret], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(calls).IsEqualTo(0);
        var wrongResult = new BoundScalarFunction([], typeof(long), static (_, _) => 0, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        await Assert.That(() => wrongResult.Invoke([], CancellationToken.None)).Throws<InvalidOperationException>();
        var exact = new BoundScalarFunction([typeof(object)], typeof(object), static (values, _) => values[0], ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        await Assert.That(() => exact.Invoke(["derived"], CancellationToken.None)).Throws<ArgumentException>();
        var instance = new object();
        await Assert.That(exact.Invoke([instance], CancellationToken.None)).IsSameReferenceAs(instance);
    }

    /// <summary>Checks cancellation before, during and after callbacks and secret-safe failures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationAndErrors()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var calls = 0;
        var bound = new BoundScalarFunction([typeof(int)], typeof(int), (_, _) => ++calls, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        await Assert.That(() => bound.Invoke([null], canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(0);
        using var during = new CancellationTokenSource();
        var cooperative = new BoundScalarFunction(
            [],
            typeof(int),
            (_, token) =>
            {
                during.Cancel();
                throw new OperationCanceledException(token);
            },
            ScalarNullHandling.Strict,
            ScalarVolatility.Immutable);
        var cancellation = await Assert.That(() => cooperative.Invoke([], during.Token)).Throws<OperationCanceledException>();
        await Assert.That(cancellation!.CancellationToken).IsEqualTo(during.Token);
        using var after = new CancellationTokenSource();
        var completes = new BoundScalarFunction(
            [],
            typeof(int),
            (_, _) =>
            {
                after.Cancel();
                return 0;
            },
            ScalarNullHandling.Strict,
            ScalarVolatility.Immutable);
        await Assert.That(() => completes.Invoke([], after.Token)).Throws<OperationCanceledException>();
        foreach (var error in new Exception[] { new ArgumentException(Secret), new OperationCanceledException(Secret) })
        {
            var throwing = new BoundScalarFunction([], typeof(int), (_, _) => throw error, ScalarNullHandling.Strict, ScalarVolatility.Immutable);
            var failure = await Assert.That(() => throwing.Invoke([], CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(failure!.Message).IsEqualTo("Scalar function execution failed.");
            await Assert.That(failure.InnerException).IsNull();
        }
    }
}
