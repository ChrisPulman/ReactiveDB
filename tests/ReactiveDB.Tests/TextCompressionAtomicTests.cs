// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks atomic publication of compressed text exports.</summary>
public sealed class TextCompressionAtomicTests
{
    /// <summary>Contents of an existing destination.</summary>
    private const string Original = "existing destination";

    /// <summary>Existing destinations are preserved unless overwrite is requested.</summary>
    /// <param name="file">Compressed destination name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("out.csv.gz")]
    [Arguments("out.json.zst")]
    public async Task ExistingDestinationRequiresOverwrite(string file)
    {
        using var root = new TransferRoot();
        var destination = root.Combine(file);
        await File.WriteAllTextAsync(destination, Original);

        await Assert.That(async () => await root.ExecuteAsync($"COPY (SELECT 1 AS v) TO '{file}'"))
            .Throws<IOException>();
        await Assert.That(await File.ReadAllTextAsync(destination)).IsEqualTo(Original);
        await Assert.That(Directory.GetFiles(root.Path).Length).IsEqualTo(1);
    }

    /// <summary>Late query failures leave neither a published partial export nor a staging file.</summary>
    /// <param name="file">Compressed destination name.</param>
    /// <param name="exists">Whether an existing destination should survive the failed overwrite.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("out.csv.gz", false)]
    [Arguments("out.csv.gz", true)]
    [Arguments("out.json.zst", false)]
    [Arguments("out.json.zst", true)]
    public async Task LateEvaluationFailureCleansStaging(string file, bool exists)
    {
        using var root = new TransferRoot();
        var destination = root.Combine(file);
        if (exists)
        {
            await File.WriteAllTextAsync(destination, Original);
        }

        const string source = "SELECT CASE WHEN i = 9999 THEN ERROR('late failure') ELSE i END AS v FROM range(10000) r(i)";
        await Assert.That(async () => await root.ExecuteAsync($"COPY ({source}) TO '{file}' (OVERWRITE true)"))
            .Throws<FormatException>().WithMessage("late failure");

        await Assert.That(File.Exists(destination)).IsEqualTo(exists);
        if (exists)
        {
            await Assert.That(await File.ReadAllTextAsync(destination)).IsEqualTo(Original);
        }

        await Assert.That(Directory.GetFiles(root.Path).Length).IsEqualTo(exists ? 1 : 0);
    }
}
