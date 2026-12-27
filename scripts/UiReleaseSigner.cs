// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using SafeSign.Signing;
using SafeSign.Signing.Cms;
using SafeSign.Signing.Pe;

namespace ReactiveDB.Verification;

/// <summary>Creates the signed application release from the unsigned archives in one signing session.</summary>
internal static class UiReleaseSigner
{
    /// <summary>Signs the Windows programs, writes all archives and signs the manifest.</summary>
    /// <param name="input">The directory with the unsigned archives. It is not changed.</param>
    /// <param name="output">The directory for the release, which must not exist.</param>
    /// <param name="version">The release version.</param>
    /// <param name="session">The signing session.</param>
    /// <param name="log">Receives the name of each file and what happened to it.</param>
    /// <returns>A task that completes after all files are written.</returns>
    /// <exception cref="IOException">The output directory exists.</exception>
    internal static async Task SignAsync(string input, string output, string version, SigningSession session, TextWriter log)
    {
        UiRelease.ValidateInventory(input, version, signed: false);
        if (Path.Exists(output))
        {
            throw new IOException($"'{output}' already exists.");
        }

        _ = Directory.CreateDirectory(output);
        foreach (var runtime in UiRelease.Runtimes)
        {
            var name = UiRelease.GetArchive(version, runtime);
            var files = UiArchive.Read(Path.Combine(input, name), runtime);
            if (UiRelease.IsWindows(runtime))
            {
                await SignImagesAsync(files, runtime, session, log);
                UiArchive.Write(Path.Combine(output, name), files, runtime);
                continue;
            }

            // Linux and macOS programs cannot carry an Authenticode signature. The signed manifest protects their archives.
            File.Copy(Path.Combine(input, name), Path.Combine(output, name));
        }

        var manifest = UiRelease.CreateManifest(output, version);
        await File.WriteAllBytesAsync(Path.Combine(output, UiRelease.GetManifest(version)), manifest);
        await File.WriteAllBytesAsync(Path.Combine(output, UiRelease.GetSignature(version)), await SignDetachedAsync(manifest, session));
        await log.WriteLineAsync($"Signed {UiRelease.GetManifest(version)}");
    }

    /// <summary>Creates a detached CMS signature with a timestamp over exact bytes.</summary>
    /// <param name="content">The signed bytes, which are not part of the result.</param>
    /// <param name="session">The signing session.</param>
    /// <returns>The DER signature.</returns>
    internal static async Task<byte[]> SignDetachedAsync(byte[] content, SigningSession session) =>
        await CmsSignedDataBuilder.CreateAsync(
            session,
            new(
                CmsOids.Data,
                EncodedContent: default,
                DigestInput: content,
                [CmsAttributes.SigningTime(session.Time.GetUtcNow()), CmsAttributes.SigningCertificateV2(session.Certificate.Certificate)],
                CmsTimestampPlacement.Cms),
            CancellationToken.None);

    /// <summary>Signs every program and library that has no signature yet.</summary>
    /// <param name="files">The files, whose content is replaced.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="session">The signing session.</param>
    /// <param name="log">Receives the progress.</param>
    /// <returns>A task that completes after all files are signed.</returns>
    private static async Task SignImagesAsync(List<UiFile> files, string runtime, SigningSession session, TextWriter log)
    {
        // The names come from an archive, so they are never used as paths.
        var work = Directory.CreateTempSubdirectory("reactivedb-ui-sign-");
        try
        {
            var signer = new PeFileSigner();
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                if (!UiImage.IsImage(file))
                {
                    continue;
                }

                if (UiImage.HasSignature(file.Content))
                {
                    await log.WriteLineAsync($"Kept the signature of {runtime} {file.Name}");
                    continue;
                }

                var path = Path.Combine(work.FullName, $"{index}.dll");
                await File.WriteAllBytesAsync(path, file.Content);
                await signer.SignAsync(new(path, path, session), CancellationToken.None);
                files[index] = file with { Content = await File.ReadAllBytesAsync(path) };
                await log.WriteLineAsync($"Signed {runtime} {file.Name}");
            }
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(work);
        }
    }
}
