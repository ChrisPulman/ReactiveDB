// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Modular encryption serialization.</summary>
public static partial class Parquet
{
    /// <summary>Reserves one invocation while enforcing the existing per-file encryption limit.</summary>
    /// <param name="invocations">Number of invocations already reserved.</param>
    /// <exception cref="InvalidOperationException">The per-file budget is exhausted.</exception>
    internal static void ReserveEncryptionInvocation(ref uint invocations)
    {
        if (invocations == uint.MaxValue)
        {
            throw new InvalidOperationException("The Parquet file encryption invocation budget is exhausted.");
        }

        invocations++;
    }

    /// <summary>Snapshots credentials and authenticated identities before emitting bytes.</summary>
    private sealed class WriteEncryption : IDisposable
    {
        /// <summary>Selected page-body encryption mode.</summary>
        private readonly ParquetEncryptionAlgorithm _algorithm;

        /// <summary>Footer credential.</summary>
        private readonly byte[] _footerKey = [];

        /// <summary>Per-column credentials.</summary>
        private readonly byte[][] _keys;

        /// <summary>Per-column explicit key identifiers.</summary>
        private readonly byte[]?[] _metadata;

        /// <summary>Complete file additional authenticated data.</summary>
        private readonly byte[] _fileAad;

        /// <summary>Number of encrypted modules emitted for this file.</summary>
        private uint _invocations;

        /// <summary>Initializes a new instance of the <see cref="WriteEncryption"/> class.</summary>
        /// <param name="options">Credential selection.</param>
        /// <param name="leaves">Physical columns.</param>
        /// <exception cref="NotSupportedException">The algorithm is unsupported.</exception>
        internal WriteEncryption(ParquetEncryptionWriteOptions options, List<WriteLeaf> leaves)
        {
            ArgumentNullException.ThrowIfNull(options.KeyResolver);
            if (!Enum.IsDefined(options.Algorithm))
            {
                throw new NotSupportedException("The Parquet modular encryption algorithm is unsupported.");
            }

            _algorithm = options.Algorithm;
            EncryptFooter = options.EncryptFooter;
            FooterKeyMetadata = options.FooterKeyMetadata.ToArray();
            var prefix = options.AadPrefix.ToArray();
            var unique = RandomNumberGenerator.GetBytes(WriteValue8);
            _fileAad = [.. prefix, .. unique];
            var algorithm = new WriteCompact();
            if (options.StoreAadPrefix && prefix.Length != 0)
            {
                algorithm.Bytes(1, prefix);
            }

            algorithm.Bytes(WriteValue2, unique);
            algorithm.Bool(WriteValue3, !options.StoreAadPrefix && prefix.Length != 0);
            var union = new WriteCompact();
            union.Struct(_algorithm == ParquetEncryptionAlgorithm.AesGcmV1 ? 1 : WriteValue2, algorithm.Finish());
            AlgorithmMetadata = union.Finish();
            _keys = new byte[leaves.Count][];
            _metadata = new byte[]?[leaves.Count];
            Array.Fill(_keys, Array.Empty<byte>());
            try
            {
                _footerKey = ParquetCrypto.ResolveKey(options.KeyResolver, FooterKeyMetadata).ToArray();
                InitializeColumns(options, leaves);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>Gets whether the footer is encrypted.</summary>
        internal bool EncryptFooter { get; }

        /// <summary>Gets serialized algorithm metadata.</summary>
        internal byte[] AlgorithmMetadata { get; }

        /// <summary>Gets the footer key identifier.</summary>
        internal byte[] FooterKeyMetadata { get; }

        /// <summary>Clears file-owned credential copies after writing.</summary>
        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(_footerKey);
            foreach (var key in _keys)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        /// <summary>Determines whether a column has its own key identifier.</summary>
        /// <param name="column">Column ordinal.</param>
        /// <returns>Whether a column-specific key was selected.</returns>
        internal bool HasColumnKey(int column) => _metadata[column] is not null;

        /// <summary>Protects one column module.</summary>
        /// <param name="bytes">Plain module.</param>
        /// <param name="module">Module kind.</param>
        /// <param name="location">Row group, column and data page ordinals.</param>
        /// <returns>Length-prefixed ciphertext in the selected module mode.</returns>
        /// <exception cref="InvalidOperationException">The per-file encryption invocation budget is exhausted.</exception>
        internal byte[] Protect(byte[] bytes, ParquetModule module, (int Group, int Column, int Page) location)
        {
            ReserveEncryptionInvocation(ref _invocations);
            return _algorithm == ParquetEncryptionAlgorithm.AesGcmCtrV1 && module is ParquetModule.DataPage or ParquetModule.DictionaryPage
                ? ParquetCrypto.EncryptCtr(bytes, _keys[location.Column])
                : ParquetCrypto.Encrypt(bytes, _keys[location.Column], ParquetCrypto.ModuleAad(_fileAad, module, location.Group, location.Column, location.Page));
        }

        /// <summary>Serializes the column credential discriminator.</summary>
        /// <param name="column">Column ordinal.</param>
        /// <param name="path">Physical schema path.</param>
        /// <returns>ColumnCryptoMetaData structure.</returns>
        internal byte[] ColumnMetadata(int column, string[] path)
        {
            var union = new WriteCompact();
            if (_metadata[column] is { } metadata)
            {
                var key = new WriteCompact();
                key.List(1, WriteValue8, WritePath(path));
                key.Bytes(WriteValue2, metadata);
                union.Struct(WriteValue2, key.Finish());
            }
            else
            {
                union.Struct(1, [0]);
            }

            return union.Finish();
        }

        /// <summary>Encrypts or signs the completed file metadata.</summary>
        /// <param name="bytes">Serialized FileMetaData.</param>
        /// <returns>Footer region including crypto metadata or signature.</returns>
        internal byte[] Footer(byte[] bytes)
        {
            ReserveEncryptionInvocation(ref _invocations);
            var aad = ParquetCrypto.ModuleAad(_fileAad, ParquetModule.Footer);
            if (!EncryptFooter)
            {
                return [.. bytes, .. ParquetCrypto.Sign(bytes, _footerKey, aad)];
            }

            var metadata = new WriteCompact();
            metadata.Struct(1, AlgorithmMetadata);
            metadata.Bytes(WriteValue2, FooterKeyMetadata);
            return [.. metadata.Finish(), .. ParquetCrypto.Encrypt(bytes, _footerKey, aad)];
        }

        /// <summary>Invokes the host selector without exposing callback diagnostics.</summary>
        /// <param name="selector">Optional metadata selector.</param>
        /// <param name="path">Physical column path.</param>
        /// <returns>Selected metadata, or null for the footer key.</returns>
        /// <exception cref="OperationCanceledException">The selector cancels.</exception>
        /// <exception cref="InvalidOperationException">The selector fails.</exception>
        private static ReadOnlyMemory<byte>? SelectColumnMetadata(Func<IReadOnlyList<string>, ReadOnlyMemory<byte>?>? selector, string[] path)
        {
            try
            {
                return selector?.Invoke(Array.AsReadOnly(path));
            }
            catch (OperationCanceledException exception)
            {
                throw new OperationCanceledException(exception.CancellationToken);
            }
            catch (Exception)
            {
                throw ParquetCrypto.KeyRequired();
            }
        }

        /// <summary>Snapshots every selected column credential.</summary>
        /// <param name="options">Credential callbacks.</param>
        /// <param name="leaves">Physical columns.</param>
        private void InitializeColumns(ParquetEncryptionWriteOptions options, List<WriteLeaf> leaves)
        {
            for (var column = 0; column < leaves.Count; column++)
            {
                var metadata = SelectColumnMetadata(options.ColumnKeyMetadata, leaves[column].Path);
                _metadata[column] = metadata?.ToArray();
                _keys[column] = metadata is { } identifier
                    ? ParquetCrypto.ResolveKey(options.KeyResolver, identifier).ToArray()
                    : _footerKey;
            }
        }
    }
}
