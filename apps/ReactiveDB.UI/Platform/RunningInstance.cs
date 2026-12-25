// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Platform;

/// <summary>
/// Hands files to an application that is already running for the same user and the same settings.
/// Only the user can connect, and only paths are exchanged.
/// </summary>
/// <param name="profile">Path of the settings, which tells applications with different settings apart.</param>
internal sealed class RunningInstance(string profile)
{
    /// <summary>Longest message.</summary>
    private const int MessageLength = 1024 * 1024;

    /// <summary>Length of the number before a message.</summary>
    private const int HeaderLength = sizeof(int);

    /// <summary>Characters of the name that depend on the settings. The path of a Unix socket must be short.</summary>
    private const int KeyLength = 16;

    /// <summary>Stands for every process where Windows asks for one.</summary>
    private const int AnyProcess = -1;

    /// <summary>Answer to a message.</summary>
    private const byte Received = 1;

    /// <summary>Message that confirms the reception.</summary>
    private static readonly byte[] Answer = [Received];

    /// <summary>How long a message can take before the application opens the files itself.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    /// <summary>Name of the connection.</summary>
    private readonly string _name = $"ReactiveDB.UI-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile)))[..KeyLength]}";

    /// <summary>Hands paths to the running application.</summary>
    /// <param name="paths">Paths, which can be empty to find out whether it is running.</param>
    /// <returns>Whether it received them.</returns>
    internal async Task<bool> TryHandOverAsync(IReadOnlyList<string> paths)
    {
        using var limit = new CancellationTokenSource(Limit);
        await using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            // An application that listens answers at once.
            await pipe.ConnectAsync(TimeSpan.Zero, limit.Token).ConfigureAwait(false);
            if (paths.Count != 0 && OperatingSystem.IsWindows())
            {
                // The user has started this program, so only it can let the other one show its window in front.
                _ = NativeMethods.AllowForeground(AnyProcess);
            }

            var message = JsonSerializer.SerializeToUtf8Bytes([.. paths], PathsJson.Default.StringArray);
            await pipe.WriteAsync(BitConverter.GetBytes(message.Length), limit.Token).ConfigureAwait(false);
            await pipe.WriteAsync(message, limit.Token).ConfigureAwait(false);
            var answer = new byte[1];
            return await pipe.ReadAsync(answer, limit.Token).ConfigureAwait(false) == 1 && answer[0] == Received;
        }
        catch (Exception error) when (IsExpected(error))
        {
            return false;
        }
    }

    /// <summary>Receives paths until the application ends. It does nothing when another application with the same settings already receives them.</summary>
    /// <param name="open">Receives the paths on a worker thread.</param>
    /// <param name="cancellationToken">Ends the reception.</param>
    /// <returns>Completion after the end.</returns>
    internal async Task ListenAsync(Action<string[]> open, CancellationToken cancellationToken)
    {
        if (await TryHandOverAsync([]).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            var waiting = CreateServer();
            try
            {
                while (true)
                {
                    await waiting.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                    // The next connection is accepted before this one is answered, so that the name never disappears.
                    var connected = waiting;
                    waiting = CreateServer();
                    await using var owned = connected.ConfigureAwait(false);
                    await ReceiveAsync(connected, open, cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                await waiting.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception error) when (IsExpected(error))
        {
            // Other starts open their files themselves.
            System.Diagnostics.Trace.TraceInformation($"Files of other starts are not received: {error.Message}");
        }
    }

    /// <summary>Reports whether a problem means that there is no other application, or that it does not answer.</summary>
    /// <param name="error">Problem. A connection on Linux and macOS is a file, which cannot be used in a temporary folder with a long path.</param>
    /// <returns>Whether the application continues on its own.</returns>
    private static bool IsExpected(Exception error) =>
        error is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException or ArgumentException;

    /// <summary>Reads one message and answers it.</summary>
    /// <param name="pipe">Connection.</param>
    /// <param name="open">Receives the paths.</param>
    /// <param name="cancellationToken">Ends the reception.</param>
    /// <returns>Completion after the answer.</returns>
    private static async Task ReceiveAsync(NamedPipeServerStream pipe, Action<string[]> open, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            var header = new byte[HeaderLength];
            await pipe.ReadExactlyAsync(header, limit.Token).ConfigureAwait(false);
            var length = BitConverter.ToInt32(header);
            if (length is < 0 or > MessageLength)
            {
                return;
            }

            var message = new byte[length];
            await pipe.ReadExactlyAsync(message, limit.Token).ConfigureAwait(false);
            var paths = JsonSerializer.Deserialize(message, PathsJson.Default.StringArray) ?? [];
            await pipe.WriteAsync(Answer, limit.Token).ConfigureAwait(false);
            if (paths.Length != 0)
            {
                open(paths);
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && (error is JsonException || IsExpected(error)))
        {
            System.Diagnostics.Trace.TraceInformation($"A message of another start was not understood: {error.Message}");
        }
    }

    /// <summary>Creates the end of a connection that waits.</summary>
    /// <returns>The connection.</returns>
    private NamedPipeServerStream CreateServer() => new(
        _name,
        PipeDirection.InOut,
        NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
}
