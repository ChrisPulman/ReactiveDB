// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQLite table import with and without a secondary index.</summary>
/// <remarks>Both SQLite-generated images contain telemetry IDs 0–63, sensor ID modulo 8 and value ID multiplied by 10.
/// The indexed image additionally declares a non-unique index on sensor.</remarks>
[MemoryDiagnoser]
[DebuggerDisplay("SQLite index import")]
public class SqliteImportIndexBenchmarks
{
    /// <summary>Fixture row count.</summary>
    private const long RowCount = 64;

    /// <summary>Rows per import batch.</summary>
    private const int BatchRows = 16;

    /// <summary>Sum of sensor identifiers in the fixture.</summary>
    private const long SensorTotal = 224;

    /// <summary>Sum of readings in the fixture.</summary>
    private const long ValueTotal = 20_160;

    /// <summary>SQLite-generated image without a secondary index, Brotli compressed.</summary>
    private const string PlainImage = "G/8fAGTpu/xkOjepLimxBfhg8ksy9I838b2jf0NNPKFhGgaeW0IBFUgaiQeKeQ6dTmXK8c6lGtUqtuvZymrdpXunZj2tDHADRChq"
        + "WQCgMDiDAKBhIsIntwGAguRZF+0AgDINZBrguBOSb2goDoubbbH0fOi19ezez5yoEtVLFatZyqpZrHjFUlZ024pt19IqV7lmqTKl"
        + "qltVq5erVKx6PatCqXqJVo9WnXt06Z6vidaO9XH6nYQCgDg7ABS13wP5JZ/ltTyW23JZLsgJOSi7ZJOskkUyUybIcOkv3aWdNJU6"
        + "UllKSUHJlESJkABxF0f+z9/4HT/ju3yFL/Bx3sdbeS0v5Tk8mUfxQO7B7bk51+dqXJaLcDYncSQHsRe7sLL/tH+wP7ffAwAAAH0N"
        + "FdGAilRvKqwBlVEdqZAGVDbVnApqQKVVXSqgAZWDqkz5GlApVdLkaXBSKt/kanBUKpVymoimbIIoCw/KjCNliP8ovfCLSSt8ZVLF"
        + "B5QiXqNk8SIliccpseNeSmAzxWelict8E8tUimE0RTOQouhOkbSlCBpTeGqasJQ3FkUplGwKIZGCCacg/CgQpoCmjX/BL+MnfCBf"
        + "4Rn5CHfIW7hEXsJZ8hQOk4ew07hnvXFjKQmziZlI9ueHG1cNiLqvcdGA6NDZOGtAVC1tThqcsL7NUYMjVjWkAZFKG6MB0RQ0Ng2I"
        + "tnSjGxJrHBJiVPOy4d5ZgwZHRw==";

    /// <summary>Same rows with a secondary sensor index, Brotli compressed.</summary>
    private const string IndexedImage = "G/8vAMREnP5LtmolbacbQgYM7xMCQn1/or+NPcs7+hfUgAcjkoRSLUFNSliwCgWo1ilItQRSQIzeUC6nNGuOkxxaecVlttxl02Sz"
        + "7XfadsNdkn7KJWaaSRIi8rbGjCMioZFMfwQaAHjqOvWZHCJyGCGciBGyB6u7UNJZwzu+ZeOyy9qtJ7vstOf6O2+63c7b74T90M+v"
        + "tGh2lUXJksstLFojod4lyy+Hdy1ftm7LWlJTwwe2nm2xUTbu7mQnq8zOLbPoQNKy5SbJksutsmjxRSslK6y05LKzK62ZLL1ozY5k"
        + "3tK/diR3rK/Q6SQUALTmENFMznuEv/AzvsbHeBsv42k8jHtwK67FpTgXp+BoHIS9sBO2xAZYHcthESYwgA7Uoxx5iOx/+82+s8/s"
        + "XXvFnraH7E67wa6wC+x0O84OtX1sZ9vKNrK1bEVbwqZtyDqtwSqt0DLmcv7M+SHn85z3iIiIKH+MTguxU7ebTgmxC24bnRRil3Ib"
        + "6YQQO3Fr6LgQO++W0zEhds4thFGh2LmxMCIUOdejw0pq0iFV6qDydaAi7Tf/p32Nfwm9jb8KPeYPtNv8mnaZn9FO80PaMfAd2q7r"
        + "tK0uCa11VmjRCdqsw7RJ+2ijdtIGbaH1Wk/rapVQW0uFRDNaoyGtVodWqU4rVaoVMi3vJZQ1+iuUmn7QEtNnWmx6R4tML2mh6Qkt"
        + "MN2n+aZbQl5dFXJ1gUKnqekYzXn9QSErxCx7hIwQs98upIWY3SapWCjmtVKRUMQrBBVi1sVCEGIOEyElxJzqC6JQLcFXdXB9YYrP"
        + "ybcAIC0kFEVpIpqxkwj/4Hf8hG/xBT7Ge3gTr+IFPI3H8CDuwe24CdfgMlyAs3AKjsMROAj7YDfsgK2wCdbDGlgJy2AxzGAMA+hC"
        + "C+pQiWLkIg2x/+wP+8m+sc/sA3vLXrHn7Al7yO6x2+wGu8ousfPsDDuJiIjIb1KeWacrhummmRpKQGiGKYbooolqirEImZpkkE4a"
        + "qaKInEilTDBABw1UUkg2JP04/bRTTwUFZMKnG6OPNuooJ5/0uznxMY+Kj7lXfMyt4mOuFR9zmfiY88THHHsfx+IjHhEfcY/4iFvE"
        + "R5yIj7hUfMS54iOOvI8i";

    /// <summary>Prepared image without an index.</summary>
    private readonly byte[] _plain = Decode(PlainImage);

    /// <summary>Prepared image with an index.</summary>
    private readonly byte[] _indexed = Decode(IndexedImage);

    /// <summary>Verifies imported rows and index presence for both sources.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await VerifyAsync(_plain, false);
        await VerifyAsync(_indexed, true);
    }

    /// <summary>Imports the table without a secondary index.</summary>
    /// <returns>Committed migration statistics.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> WithoutIndex() => ImportAsync(_plain, new());

    /// <summary>Imports the same table with its secondary index.</summary>
    /// <returns>Committed migration statistics.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> WithIndex() => ImportAsync(_indexed, new());

    /// <summary>Requires the index in the same pass as table selection.</summary>
    /// <returns>Committed migration statistics.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> RequireIndex() => ImportAsync(_indexed, new(), SqliteIndexImportMode.RequireAll);

    /// <summary>Inspects the schema separately before requiring the index.</summary>
    /// <returns>Committed migration statistics.</returns>
    /// <exception cref="InvalidOperationException">The fixture index cannot be rebuilt.</exception>
    [Benchmark]
    public async Task<SqliteMigrationResult> PreviewThenRequire()
    {
        await using var stream = new MemoryStream(_indexed, false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var indexes = await SqliteMigration.InspectIndexesAsync(source, [], CancellationToken.None);
        if (indexes is not [{ CanRebuild: true }])
        {
            throw new InvalidOperationException("Expected one supported SQLite index.");
        }

        return await SqliteMigration.ImportTablesAsync(new Database(), source, [], BatchRows, SqliteIndexImportMode.RequireAll, CancellationToken.None);
    }

    /// <summary>Decodes an independent SQLite-generated image.</summary>
    /// <param name="encoded">Brotli-compressed base64.</param>
    /// <returns>Snapshot bytes.</returns>
    private static byte[] Decode(string encoded)
    {
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var target = new MemoryStream();
        compressed.CopyTo(target);
        return target.ToArray();
    }

    /// <summary>Imports all source tables into an empty database.</summary>
    /// <param name="bytes">Source image.</param>
    /// <param name="database">Destination.</param>
    /// <param name="mode">Policy for explicit indexes.</param>
    /// <returns>Committed migration statistics.</returns>
    private static async Task<SqliteMigrationResult> ImportAsync(byte[] bytes, Database database, SqliteIndexImportMode mode = SqliteIndexImportMode.Supported)
    {
        await using var stream = new MemoryStream(bytes, false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await SqliteMigration.ImportTablesAsync(database, source, [], BatchRows, mode, CancellationToken.None);
    }

    /// <summary>Checks the imported data and explicit index metadata.</summary>
    /// <param name="bytes">Source image.</param>
    /// <param name="indexed">Whether the source includes the index.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">Import does not match the fixture.</exception>
    private static async Task VerifyAsync(byte[] bytes, bool indexed)
    {
        var database = new Database();
        var result = await ImportAsync(bytes, database);
        var totals = await database.Current.QuerySql("SELECT COUNT(*) AS n, SUM(sensor) AS sensors, SUM(value) AS readings FROM telemetry", CancellationToken.None).SingleAsync();
        var indexes = await database.Current.QuerySql("SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'telemetry_sensor'", CancellationToken.None).ToArrayAsync();
        if (result.Rows != RowCount || result.Batches != RowCount / BatchRows || !result.Atomic || indexes.Length != (indexed ? 1 : 0)
            || Convert.ToInt64(totals["n"], CultureInfo.InvariantCulture) != RowCount
            || Convert.ToInt64(totals["sensors"], CultureInfo.InvariantCulture) != SensorTotal
            || Convert.ToInt64(totals["readings"], CultureInfo.InvariantCulture) != ValueTotal)
        {
            throw new InvalidOperationException("SQLite index import differs from the fixture.");
        }
    }
}
