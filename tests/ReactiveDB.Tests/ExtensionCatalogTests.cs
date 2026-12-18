// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sanitized immutable catalog captures.</summary>
public sealed class ExtensionCatalogTests
{
    /// <summary>Selected extension identity.</summary>
    private const string ExtensionId = "sample";

    /// <summary>Captures original version text and state without running factories.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CapturesMetadata()
    {
        var descriptor = new StaticExtensionDescriptor<string, string>(
            ExtensionId,
            "1.2.3-rc.1+build.01",
            ("1.0.0-alpha+min", "2.0.0+max"),
            ["base"],
            [],
            (["secret"], ["memory"], ["scalar"]),
            static _ => throw new InvalidOperationException());
        var plan = new List<StaticExtensionDescriptor<string, string>> { descriptor };
        var installed = new List<string> { ExtensionId };
        var loaded = new List<string>();
        var failures = new Dictionary<string, ExtensionCatalogFailure> { [ExtensionId] = ExtensionCatalogFailure.PolicyDenied };
        var rows = plan.CaptureCatalog(installed, loaded, failures);
        installed.Clear();
        loaded.Add(ExtensionId);
        failures.Clear();
        plan.Clear();
        var row = rows[0];
        await Assert.That(row.ExtensionName).IsEqualTo(ExtensionId);
        await Assert.That(row.ExtensionVersion).IsEqualTo("1.2.3-rc.1+build.01");
        await Assert.That(row.Bundled).IsTrue();
        await Assert.That(row.Installed).IsTrue();
        await Assert.That(row.Loaded).IsFalse();
        await Assert.That(row.Dependencies[0]).IsEqualTo("base");
        await Assert.That(row.Capabilities[0]).IsEqualTo("scalar");
        await Assert.That(row.MinimumEngineVersion).IsEqualTo("1.0.0-alpha+min");
        await Assert.That(row.MaximumEngineVersion).IsEqualTo("2.0.0+max");
        await Assert.That(row.FailureCode).IsEqualTo(ExtensionCatalogFailure.PolicyDenied);
        plan.Add(descriptor);
        var next = plan.CaptureCatalog(installed, loaded, failures)[0];
        await Assert.That(next.Installed).IsFalse();
        await Assert.That(next.Loaded).IsTrue();
        await Assert.That(next.FailureCode).IsEqualTo(ExtensionCatalogFailure.None);
        await Assert.That(Array.Empty<StaticExtensionDescriptor<string, string>>().CaptureCatalog([], [], failures).Length).IsEqualTo(0);
        failures[ExtensionId] = (ExtensionCatalogFailure)int.MaxValue;
        await Assert.That(() => plan.CaptureCatalog([], [], failures)).Throws<ArgumentException>();
        await Assert.That(() => plan.CaptureCatalog(null!, [], failures)).Throws<ArgumentNullException>();
        await Assert.That(() => plan.CaptureCatalog([], null!, failures)).Throws<ArgumentNullException>();
        await Assert.That(() => plan.CaptureCatalog([], [], null!)).Throws<ArgumentNullException>();
        await Assert.That(() => ((IEnumerable<StaticExtensionDescriptor<string, string>>)null!).CaptureCatalog([], [], failures)).Throws<ArgumentNullException>();
        plan[0] = null!;
        await Assert.That(() => plan.CaptureCatalog([], [], failures)).Throws<ArgumentNullException>();
    }
}
