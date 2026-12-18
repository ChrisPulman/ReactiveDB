// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks immutable extension graphs and semantic contract compatibility.</summary>
public sealed class StaticExtensionRegistryTests
{
    /// <summary>Initial engine contract.</summary>
    private const string InitialVersion = "1.0.0";

    /// <summary>Next engine contract.</summary>
    private const string NextVersion = "2.0.0";

    /// <summary>Checks deterministic graph ordering, immutable snapshots and typed factories.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PlansAreImmutableAndDeterministic()
    {
        var dependencies = new List<string> { "base" };
        var child = Descriptor("child", dependencies, ["scalar:f(INTEGER)"]);
        dependencies.Clear();
        var root = Descriptor("base", [], ["scalar:f(VARCHAR)"]);
        var source = new List<StaticExtensionDescriptor<string, string>> { child, root, Descriptor("another", [], []) };
        var registry = new StaticExtensionRegistry<string, string>(source);
        source.Clear();
        var plan = registry.CreatePlan("1.0.0+build");
        await Assert.That(string.Join(',', plan.Select(static d => d.Id))).IsEqualTo("another,base,child");
        await Assert.That(child.Factory("value")).IsEqualTo("value");
        await Assert.That(child.Version.CompareTo(ExtensionSemanticVersion.Parse(InitialVersion))).IsEqualTo(0);
        await Assert.That(child.ConfigurationKeys[0]).IsEqualTo("mode");
        await Assert.That(child.Resources[0]).IsEqualTo("memory");
        await Assert.That(child.Capabilities[0]).IsEqualTo("scalar");
        await Assert.That(new StaticExtensionRegistry<string, string>([]).CreatePlan(InitialVersion).Length).IsEqualTo(0);
    }

    /// <summary>Rejects graph errors before factories execute.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidGraphs()
    {
        await Assert.That(static () => Registry(Descriptor("a", [], []), Descriptor("a", [], [])).CreatePlan(InitialVersion)).Throws<InvalidOperationException>();
        await Assert.That(static () => Registry(Descriptor("a", ["absent"], [])).CreatePlan(InitialVersion)).Throws<InvalidOperationException>();
        await Assert.That(static () => Registry(Descriptor("a", ["b"], []), Descriptor("b", ["a"], [])).CreatePlan(InitialVersion)).Throws<InvalidOperationException>();
        await Assert.That(static () => Registry(Descriptor("a", ["a"], [])).CreatePlan(InitialVersion)).Throws<InvalidOperationException>();
        await Assert.That(static () => Registry(Descriptor("a", [], ["f(INT)"]), Descriptor("b", [], ["F(INT)"])).CreatePlan(InitialVersion)).Throws<InvalidOperationException>();
        await Assert.That(static () => Registry(Descriptor("a", [], [])).CreatePlan("0.9.0")).Throws<InvalidOperationException>();
        await Assert.That(static () => Registry(Descriptor("a", [], [])).CreatePlan("3.0.0")).Throws<InvalidOperationException>();
        await Assert.That(static () => new StaticExtensionRegistry<string, string>(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => Registry([null!])).Throws<ArgumentNullException>();
    }

    /// <summary>Checks identifier, metadata and range guards.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidDescriptors()
    {
        foreach (var id in new[] { null, string.Empty, " ", "Upper", "1bad", "a/b", "aé" })
        {
            await Assert.That(() => Descriptor(id!, [], [])).Throws<ArgumentException>();
        }

        await Assert.That(Descriptor("a_1-b.c", [], []).Id).IsEqualTo("a_1-b.c");
        await Assert.That(static () => Descriptor("a", ["Invalid"], [])).Throws<ArgumentException>();
        await Assert.That(static () => Descriptor("a", ["b", "b"], [])).Throws<ArgumentException>();
        await Assert.That(static () => Descriptor("a", [], [" "])).Throws<ArgumentException>();
        await Assert.That(static () => Descriptor("a", null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () =>
            new StaticExtensionDescriptor<string, string>("a", InitialVersion, (NextVersion, InitialVersion), [], [], ([], [], []), static s => s)).Throws<ArgumentException>();
        await Assert.That(static () =>
            new StaticExtensionDescriptor<string, string>("a", InitialVersion, (InitialVersion, NextVersion), [], [], ([], [], []), null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks the semantic version specification precedence sequence.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SemanticVersions()
    {
        string[] ordered = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", InitialVersion, NextVersion, "2.1.0", "2.1.1"];
        for (var i = 0; i < ordered.Length; i++)
        {
            for (var j = 0; j < ordered.Length; j++)
            {
                await Assert.That(Math.Sign(ExtensionSemanticVersion.Parse(ordered[i]).CompareTo(ExtensionSemanticVersion.Parse(ordered[j])))).IsEqualTo(Math.Sign(i.CompareTo(j)));
            }
        }

        await Assert.That(ExtensionSemanticVersion.Parse("1.0.0+001").CompareTo(ExtensionSemanticVersion.Parse("1.0.0+002"))).IsEqualTo(0);
        await Assert.That(ExtensionSemanticVersion.Parse(InitialVersion).CompareTo(null)).IsEqualTo(1);
        foreach (var invalid in new[] { null, string.Empty, " ", "1.0", "01.0.0", "1.0.0-01", "1.0.0-", "1.0.0+", "1.0.0\n" })
        {
            await Assert.That(() => ExtensionSemanticVersion.Parse(invalid!)).Throws<ArgumentException>();
        }
    }

    /// <summary>Creates test descriptors.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="dependencies">Dependencies.</param>
    /// <param name="exports">Signatures.</param>
    /// <returns>Descriptor.</returns>
    private static StaticExtensionDescriptor<string, string> Descriptor(string id, IEnumerable<string> dependencies, IEnumerable<string> exports) =>
        new(id, InitialVersion, (InitialVersion, NextVersion), dependencies, exports, (["mode"], ["memory"], ["scalar"]), static s => s);

    /// <summary>Creates a test registry.</summary>
    /// <param name="descriptors">Descriptors.</param>
    /// <returns>Registry.</returns>
    private static StaticExtensionRegistry<string, string> Registry(params StaticExtensionDescriptor<string, string>[] descriptors) => new(descriptors);
}
