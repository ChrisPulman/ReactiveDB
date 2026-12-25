// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Links;

/// <summary>
/// Reads and writes invitations. The content is encrypted with AES-256-GCM under a key derived from the password, so nobody can read or
/// change an address, a certificate or a private key without the password.
/// </summary>
internal static class LinkInvitationFile
{
    /// <summary>File extension.</summary>
    internal const string Extension = ".rdblink";

    /// <summary>Shortest password that is accepted for a new file.</summary>
    internal const int MinimumPassword = 8;

    /// <summary>Largest file that is read. An invitation has a few KiB.</summary>
    private const int MaximumSize = 1_048_576;

    /// <summary>Repetitions of the key derivation, which make guessing passwords slow.</summary>
    private const int Iterations = 600_000;

    /// <summary>Size of the encryption key.</summary>
    private const int KeySize = 32;

    /// <summary>Size of the random value of the key derivation.</summary>
    private const int SaltSize = 16;

    /// <summary>Size of the random value of the encryption.</summary>
    private const int NonceSize = 12;

    /// <summary>Size of the proof that nothing was changed.</summary>
    private const int TagSize = 16;

    /// <summary>Groups of a generated password.</summary>
    private const int PasswordGroups = 4;

    /// <summary>Characters in one group of a generated password.</summary>
    private const int GroupSize = 4;

    /// <summary>Characters of generated passwords. Those that look alike are left out.</summary>
    private const string PasswordCharacters = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Gets the file type for dialogs.</summary>
    internal static (string Name, string[] Extensions) FileType { get; } = ("ReactiveDB invitations", [Extension]);

    /// <summary>Gets the first bytes of every invitation, which name its format and version.</summary>
    private static ReadOnlySpan<byte> Mark => "ReactiveDB invitation 1\n"u8;

    /// <summary>Checks the password of a new file.</summary>
    /// <param name="password">Password. Spaces around it do not count.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? CheckPassword(string password) => password.Trim().Length < MinimumPassword ? $"Use at least {MinimumPassword} characters." : null;

    /// <summary>Creates a password that is easy to read aloud.</summary>
    /// <returns>Random groups of letters and digits.</returns>
    internal static string CreatePassword()
    {
        var text = new StringBuilder();
        for (var group = 0; group < PasswordGroups; group++)
        {
            _ = text.Append(group == 0 ? string.Empty : "-").Append(RandomNumberGenerator.GetString(PasswordCharacters, GroupSize));
        }

        return text.ToString();
    }

    /// <summary>Encrypts an invitation.</summary>
    /// <param name="invitation">Content.</param>
    /// <param name="password">Password that the receiver has to enter.</param>
    /// <returns>The file content.</returns>
    internal static byte[] Write(LinkInvitation invitation, string password)
    {
        var content = JsonSerializer.SerializeToUtf8Bytes(invitation, LinkFileJson.Default.LinkInvitation);
        var file = new byte[Mark.Length + SaltSize + NonceSize + TagSize + content.Length];
        Mark.CopyTo(file);
        var salt = file.AsSpan(Mark.Length, SaltSize);
        var nonce = file.AsSpan(Mark.Length + SaltSize, NonceSize);
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(nonce);
        var start = Mark.Length + SaltSize + NonceSize;
        var key = Derive(password, salt);
        try
        {
            using var cipher = new AesGcm(key, TagSize);
            cipher.Encrypt(nonce, content, file.AsSpan(start + TagSize), file.AsSpan(start, TagSize), Mark);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(content);
        }

        return file;
    }

    /// <summary>Decrypts an invitation.</summary>
    /// <param name="path">File.</param>
    /// <param name="password">Password.</param>
    /// <returns>The invitation.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="InvalidDataException">The file is not an invitation of this version.</exception>
    /// <exception cref="CryptographicException">The password is wrong, or the file was changed.</exception>
    internal static LinkInvitation Read(string path, string password)
    {
        var information = new FileInfo(path);
        var start = Mark.Length + SaltSize + NonceSize;
        if (!information.Exists)
        {
            throw new FileNotFoundException($"The invitation '{path}' does not exist.", path);
        }

        var file = information.Length > MaximumSize ? [] : File.ReadAllBytes(path);
        if (file.Length <= start + TagSize || !file.AsSpan().StartsWith(Mark))
        {
            throw Unreadable(information);
        }

        var key = Derive(password, file.AsSpan(Mark.Length, SaltSize));
        var content = new byte[file.Length - start - TagSize];
        try
        {
            using var cipher = new AesGcm(key, TagSize);
            cipher.Decrypt(file.AsSpan(Mark.Length + SaltSize, NonceSize), file.AsSpan(start + TagSize), file.AsSpan(start, TagSize), content, Mark);
            return JsonSerializer.Deserialize(content, LinkFileJson.Default.LinkInvitation) is { IsComplete: true } invitation ? invitation : throw Unreadable(information);
        }
        catch (JsonException error)
        {
            throw Unreadable(information, error);
        }
        catch (AuthenticationTagMismatchException error)
        {
            throw new CryptographicException("The password does not fit this invitation. Check it for typing mistakes, or ask the owner of the database.", error);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(content);
        }
    }

    /// <summary>Describes a file with other contents.</summary>
    /// <param name="file">File.</param>
    /// <param name="cause">Cause, or null.</param>
    /// <returns>The error.</returns>
    private static InvalidDataException Unreadable(FileInfo file, Exception? cause = null) =>
        new($"'{file.Name}' is not an invitation that this version can read. Ask the owner of the database for a new one.", cause);

    /// <summary>Derives the encryption key.</summary>
    /// <param name="password">Password. Spaces around it come from copying and are ignored.</param>
    /// <param name="salt">Random value of the file.</param>
    /// <returns>The key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Derive(string password, ReadOnlySpan<byte> salt) => Rfc2898DeriveBytes.Pbkdf2(password.Trim(), salt, Iterations, HashAlgorithmName.SHA256, KeySize);
}
