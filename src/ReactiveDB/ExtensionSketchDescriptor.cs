// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declares the properties that two sketches must share before they can be merged.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}, Version = {Version}")]
public sealed class ExtensionSketchDescriptor
{
    /// <summary>Longest sketch name.</summary>
    internal const int NameLimit = 128;

    /// <summary>Initializes a new instance of the <see cref="ExtensionSketchDescriptor"/> class.</summary>
    /// <param name="name">Algorithm name of 1 to 128 printable ASCII characters.</param>
    /// <param name="version">Positive version of the stored payload.</param>
    /// <param name="hashSeed">Seed of the hash function.</param>
    /// <param name="errorBound">Declared error bound, from zero to one.</param>
    /// <param name="confidence">Probability that the error stays inside the bound, above zero and at most one.</param>
    /// <exception cref="ArgumentException">The name is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is outside its range.</exception>
    public ExtensionSketchDescriptor(string name, int version, ulong hashSeed, double errorBound, double confidence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        if (name.Length > NameLimit || name.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            throw new ArgumentException("Sketch names require 1 to 128 printable ASCII characters.", nameof(name));
        }

        if (errorBound is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(errorBound), "The error bound must be from zero to one.");
        }

        if (confidence is not (> 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), "The confidence must be above zero and at most one.");
        }

        Name = name;
        Version = version;
        HashSeed = hashSeed;
        ErrorBound = errorBound;
        Confidence = confidence;
    }

    /// <summary>Gets the algorithm name.</summary>
    public string Name { get; }

    /// <summary>Gets the version of new payloads. The sketch also reads every earlier version.</summary>
    public int Version { get; }

    /// <summary>Gets the seed of the hash function.</summary>
    public ulong HashSeed { get; }

    /// <summary>Gets the declared error bound.</summary>
    public double ErrorBound { get; }

    /// <summary>Gets the probability that the error stays inside the bound.</summary>
    public double Confidence { get; }
}
