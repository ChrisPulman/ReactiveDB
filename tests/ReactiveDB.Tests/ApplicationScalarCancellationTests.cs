// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks statement cancellation and sanitized application scalar failures through SQL.</summary>
public sealed class ApplicationScalarCancellationTests
{
    /// <summary>Extension bundle version.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Query invoking the application callback.</summary>
    private const string Query = "SELECT app_probe(1) AS value";

    /// <summary>Checks that the callback receives a cancellable statement token.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackReceivesCancellableStatementToken()
    {
        using var cancellation = new CancellationTokenSource();
        var observed = CancellationToken.None;
        var db = await CreateAsync((values, token) =>
        {
            observed = token;
            return values[0];
        });
        var row = await db.Current.QuerySql(Query, cancellation.Token).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(1);
        await Assert.That(observed.CanBeCanceled).IsTrue();
        await Assert.That(observed.IsCancellationRequested).IsFalse();
    }

    /// <summary>Cancellation inside the delegate wins over a returned value or callback exception.</summary>
    /// <param name="throws">Whether the callback also throws.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationInsideCallbackStopsStatement(bool throws)
    {
        using var cancellation = new CancellationTokenSource();
        var receivedCancellable = false;
        var db = await CreateAsync((values, token) =>
        {
            receivedCancellable = token.CanBeCanceled;
            cancellation.Cancel();
            if (throws)
            {
                throw new InvalidOperationException("private callback failure");
            }

            return values[0];
        });
        await Assert.That(async () => await db.Current.QuerySql(Query, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(receivedCancellable).IsTrue();
    }

    /// <summary>Pre-cancelled statements never invoke the callback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCancelledStatementSkipsCallback()
    {
        var called = false;
        var db = await CreateAsync((values, _) =>
        {
            called = true;
            return values[0];
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await db.Current.QuerySql(Query, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(called).IsFalse();
    }

    /// <summary>Callback exceptions expose neither private messages nor inner exceptions.</summary>
    /// <param name="cancellationException">Whether the callback throws an unrelated cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CallbackErrorsAreMasked(bool cancellationException)
    {
        var db = await CreateAsync((_, _) => throw (cancellationException
            ? new OperationCanceledException("private cancellation")
            : new InvalidOperationException("private failure")));
        var error = await Assert.That(async () => await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("Scalar function execution failed.");
        await Assert.That(error.InnerException).IsNull();
    }

    /// <summary>Loads a bundle containing the supplied span callback.</summary>
    /// <param name="callback">Application implementation.</param>
    /// <returns>Database with the bundle loaded.</returns>
    private static async Task<Database> CreateAsync(ApplicationScalarCallback callback)
    {
        var function = ApplicationScalarFunction.Create("app_probe", [typeof(int)], typeof(int), callback);
        var db = new Database([new("cancellation", BundleVersion, [function])]);
        _ = await db.ExecuteSqlAsync("LOAD cancellation", CancellationToken.None);
        return db;
    }
}
