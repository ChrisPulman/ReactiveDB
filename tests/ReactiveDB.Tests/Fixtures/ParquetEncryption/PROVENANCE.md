# Apache Parquet encryption fixtures

These files are unchanged copies from Apache's public `parquet-testing` data
repository at revision `dd09f3582a7aa86ad6cc6d8445972c845b7b9698` (the same
revision used by `ParquetMatrix/PROVENANCE.md`). The repository is licensed under
Apache License 2.0; this checkout already includes its license at
[`../ParquetDecimal/LICENSE.txt`](../ParquetDecimal/LICENSE.txt). The upstream
key documentation is [`data/README.md`](https://github.com/apache/parquet-testing/blob/dd09f3582a7aa86ad6cc6d8445972c845b7b9698/data/README.md#encrypted-files).

| Local file | Upstream path | Bytes | SHA-256 | Coverage |
| --- | --- | ---: | --- | --- |
| `encrypt_columns_and_footer.parquet.encrypted` | `data/encrypt_columns_and_footer.parquet.encrypted` | 4721 | `fc99c013e3e7c7aaa79ea6c9a4f70b80a2245d2fb8e67feac27eb593403c02db` | GCM encrypted footer and encrypted columns |
| `encrypt_columns_plaintext_footer.parquet.encrypted` | `data/encrypt_columns_plaintext_footer.parquet.encrypted` | 4795 | `81c55445badc672251616ce3b57663b65a6fa45990c029a72fef3d247f0e0eeb` | GCM plaintext footer signed with footer key and encrypted columns |
| `encrypt_columns_and_footer_ctr.parquet.encrypted` | `data/encrypt_columns_and_footer_ctr.parquet.encrypted` | 4655 | `789b85f6281d7140a972a6ed120bdb858ef7f00c7c8d4a2e090d890e24ceb62a` | AES-CTR encrypted footer and encrypted columns |
| `encrypt_columns_plaintext_footer_ctr.parquet.encrypted` | `data/encrypt_columns_plaintext_footer_ctr.parquet.encrypted` | 4785 | `0b928ef6bb9b6d86980dc5025436fceec70d95f330fd50539cbf6327f44cf741` | AES-CTR plaintext footer signed with footer key and encrypted columns |

Key values are the ASCII bytes of the strings below. The footer key is also the
signature key for plaintext-footer files. Both encrypted columns include their
column and offset indexes.

| Use | Key ID | ASCII key |
| --- | --- | --- |
| Footer encryption/signature | `kf` | `0123456789012345` |
| `double_field` column | `kc1` | `1234567890123450` |
| `float_field` column | `kc2` | `1234567890123451` |

Apache Arrow's `cpp/src/parquet/encryption/read_configurations_test.cc` lists
these same files as encryption configurations 2, 3, 6 and 7. Its companion
`test_encryption_util.h` supplies the keys above. That test checks that file and
page-index decryption succeeds; the upstream README and those tests do not
specify the expected rows. The matching public generator in
`cpp/src/parquet/encryption/test_encryption_util.cc` (`FileEncryptor::ForParquetTestingFiles`)
configures one row group, Snappy, Parquet 2.4, and 50 rows. The schema has eight
columns in this order: required Boolean, required INT32, repeated INT64,
required INT96, required FLOAT, required DOUBLE, optional BYTE_ARRAY, and
required FIXED_LEN_BYTE_ARRAY(10). Per row `i` (0 through 49), the expected
values are: Boolean `i % 2 == 0`; INT32 `i`; repeated INT64 `[2*i*10^12,
(2*i+1)*10^12]`; INT96 `(i, i+1, i+2)`; FLOAT `i*1.1f`; DOUBLE
`i*1.1111111`; optional bytes null for odd `i`, otherwise ASCII `parquet` plus
the three decimal digits of `i`; and ten bytes each equal to the low byte of
`i`. These data expectations come from the public Arrow generator; ReactiveDB
tests should still check its own row conversion behavior directly.

The filenames ending in `_ctr` identify the AES-CTR variants. The GCM and CTR
fixtures are distinct encrypted byte sequences even where they cover the same
footer mode and columns.
