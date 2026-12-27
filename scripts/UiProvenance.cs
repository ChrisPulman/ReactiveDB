// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Binds the signed application release to the unsigned archives of the build jobs.</summary>
internal static class UiProvenance
{
    /// <summary>Checks the inventory, the manifest and that signing changed nothing except signatures.</summary>
    /// <param name="input">The directory with the unsigned archives.</param>
    /// <param name="output">The directory with the signed release.</param>
    /// <param name="version">The release version.</param>
    /// <returns>The Windows images of the release, and whether the release signed them or kept the signature of another publisher.</returns>
    /// <exception cref="InvalidDataException">The release differs from the build.</exception>
    internal static List<(string Runtime, UiFile File, bool SignedHere)> Verify(string input, string output, string version)
    {
        UiRelease.ValidateInventory(input, version, signed: false);
        UiRelease.ValidateInventory(output, version, signed: true);
        if (!File.ReadAllBytes(Path.Combine(output, UiRelease.GetManifest(version))).AsSpan().SequenceEqual(UiRelease.CreateManifest(output, version)))
        {
            throw new InvalidDataException("The manifest does not describe the archives.");
        }

        var images = new List<(string Runtime, UiFile File, bool SignedHere)>();
        foreach (var runtime in UiRelease.Runtimes)
        {
            var name = UiRelease.GetArchive(version, runtime);
            var original = Path.Combine(input, name);
            var released = Path.Combine(output, name);
            if (UiRelease.IsWindows(runtime))
            {
                CompareImages(UiArchive.Read(original, runtime), UiArchive.Read(released, runtime), runtime, images);
                continue;
            }

            _ = UiArchive.Read(released, runtime);
            if (!File.ReadAllBytes(original).AsSpan().SequenceEqual(File.ReadAllBytes(released)))
            {
                throw new InvalidDataException($"'{name}' changed after the build.");
            }
        }

        return images;
    }

    /// <summary>Compares the files of a Windows package.</summary>
    /// <param name="original">The files of the build.</param>
    /// <param name="released">The released files.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="images">Receives the programs and libraries.</param>
    /// <exception cref="InvalidDataException">A file was added, removed or changed.</exception>
    private static void CompareImages(List<UiFile> original, List<UiFile> released, string runtime, List<(string Runtime, UiFile File, bool SignedHere)> images)
    {
        if (original.Count != released.Count)
        {
            throw new InvalidDataException($"Files were added to or removed from {runtime} after the build.");
        }

        for (var index = 0; index < original.Count; index++)
        {
            var (before, after) = (original[index], released[index]);
            var isImage = UiImage.IsImage(before);
            var signedHere = isImage && !UiImage.HasSignature(before.Content);
            if (before.Name != after.Name
                || !(signedHere
                    ? ReleaseProvenance.IsSignedImageOf(before.Content, after.Content)
                    : before.Content.AsSpan().SequenceEqual(after.Content)))
            {
                throw new InvalidDataException($"'{before.Name}' of {runtime} changed after the build.");
            }

            if (isImage)
            {
                images.Add((runtime, after, signedHere));
            }
        }
    }
}
