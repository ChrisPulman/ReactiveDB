// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB;

// This application registers one scalar function and nothing else.
var calls = 0;

const int factor = 2;

var extension = new ApplicationScalarExtension("arithmetic", "1.0.0", [
    ApplicationScalarFunction.Create<int, int>("app_double_it", value =>
    {
        calls++;
        return value * factor;
    }),
]);

var database = new Database([extension]);

await RequireErrorAsync("app_double_it(4)", "ExtensionNotBundled").ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("LOAD arithmetic", CancellationToken.None).ConfigureAwait(false);

var row = await database.Current.QuerySql("SELECT app_double_it(4) AS doubled, app_double_it(NULL) AS missing", CancellationToken.None).SingleAsync().ConfigureAwait(false);

const int expected = 8;

if (row["doubled"] is not expected || row["missing"] is not null || calls != 1)
{
    throw new InvalidOperationException("The scalar function returned an unexpected result.");
}

// Functions of the other application are not available here.
await RequireErrorAsync("app_other(4)", "ExtensionNotBundled").ConfigureAwait(false);

await RequireErrorAsync("ST_AsText(ST_Point(1, 2))", "ExtensionNotLoaded").ConfigureAwait(false);

if (RuntimeFeature.IsDynamicCodeSupported || Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Length != 0)
{
    throw new InvalidOperationException("Publish this application with Native AOT. It must not generate code or load libraries.");
}

await Console.Out.WriteLineAsync("Minimal scalar application passed.").ConfigureAwait(false);

async Task RequireErrorAsync(string expression, string code)
{
    try
    {
        _ = await database.Current.QuerySql($"SELECT {expression} AS v", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
    }
    catch (FormatException error) when (error.Message.StartsWith(code, StringComparison.Ordinal))
    {
        return;
    }

    throw new InvalidOperationException($"Expected {code} for {expression}.");
}
