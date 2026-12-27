# Iceberg version 3 fixture provenance

Each ZIP file contains one table or one set of values from a public repository. The files inside have their original bytes. Only the ZIP container was made here, and `Z` in the last table is its hash. Files that the tests do not need were left out. The tests that damage a fixture change it in memory.

| Source | Repository | Revision | License | Writer |
| --- | --- | --- | --- | --- |
| D | https://github.com/duckdb/duckdb-iceberg | `e5e397f553a634e8513186b91a858025549041a4` | MIT | Apache Iceberg Java, Spark or pyiceberg, as listed |
| P | https://github.com/apache/parquet-testing | `dd09f3582a7aa86ad6cc6d8445972c845b7b9698` | Apache-2.0 | Apache Spark |
| I | https://github.com/apache/iceberg | `810f7d3acf6937e98ef406ea2845193fc19ca0c6` | Apache-2.0 | Apache Iceberg Java |

| ZIP file | Source | Path in the source | Content |
| --- | --- | --- | --- |
| `deletion-vector.zip` | D | `data/persistent/iceberg_verification/v3/deletion-vector-parquet-data` | Verification table of Iceberg Java 1.11 with one Puffin deletion vector. |
| `initial-default.zip` | D | `data/persistent/iceberg_verification/v3/initial-default-parquet-data` | Verification table of Iceberg Java 1.11 with columns added with `initial-default`. |
| `row-lineage.zip` | D | `data/persistent/row_lineage_stored_columns/warehouse/default/row_lineage_stored_columns` | Upgraded table with stored and inherited row lineage. |
| `typed-defaults.zip` | D | `data/persistent/add_columns_with_defaults/default.db/add_columns_with_defaults` | Defaults of all primitive types, written by pyiceberg. The metadata declares version 2; the tests raise it to version 3 in memory. |
| `variant-shredded.zip` | D | `data/persistent/variant_null_value` | Shredded Variant column, written by Spark 4.1.4 with Iceberg 1.11. |
| `bitmap-count.zip` | D | `data/persistent/deletion_vector_bitmap_count` | One valid deletion vector and three with a damaged bitmap count. The origin repository made the damaged files. The data file is in `bare-vector`. |
| `bare-vector.zip` | D | `data/persistent/legacy_bare_deletion_vector/warehouse/default/legacy_bare_deletion_vector` | Deletion vector without a Puffin container, which must fail. |
| `moved-table.zip` | D | `data/persistent/moved_deletion_vector_path` | Table whose recorded location differs from its directory. |
| `nanosecond-partition.zip` | D | `data/persistent/partition_timestamptz_ns` | Identity partition on a nanosecond timestamp. |
| `encrypted.zip` | D | `data/persistent/encrypted_table/t_enc` | Table with `encryption-keys`, which must fail. |
| `variant-values.zip` | P | `variant` | Metadata and value bytes of single Variant values. |
| `bitmaps.zip` | I | `core/src/test/resources/org/apache/iceberg/deletes` | Serialized position bitmaps of the Iceberg core tests. |

`variant-values.txt` contains the values as ReactiveDB reads them. Every value was compared with `variant/data_dictionary.json` in source P.

The tables that `IcebergLineageFixture` writes are made by this repository for error cases and for type conversions. They are not independent.

The Apache-2.0 files keep their license; see [LICENSE.txt](../ParquetDecimal/LICENSE.txt). The MIT files keep theirs; see [LICENSE-MIT.txt](LICENSE-MIT.txt). Copyright notices of the sources: Apache Iceberg, Copyright 2017-2026 The Apache Software Foundation; Copyright 2018-2025 Stichting DuckDB Foundation.

## Hashes

| ZIP file | File | Bytes | SHA-256 |
| --- | --- | ---: | --- |
| `deletion-vector.zip` | Z | 10328 | `47b5d10b6aa4330f8a00f24946f018de37cbfb3f4baa89e6b95f586892db2dd6` |
|  | `data/a-deletes.puffin` | 443 | `d2c24c490a48b60a41a50b1835bc94e6209db9a1e612624a1bac9948e8327d07` |
|  | `data/a.parquet` | 953 | `993e686558c5e28124141e68a17b728d620a9fb27370ee9d874050f9e451b112` |
|  | `data/b.parquet` | 928 | `09db4f1fb3e2dfd93a94d18f852038b6436f88797e0c1e6753d273afbfce9c5a` |
|  | `expected/scan.json` | 705 | `38ddbc9434ebe2accc9bb149a18e12f7705c5f7312e62cf3e8a5b5bc48c4036f` |
|  | `metadata/668dbbd5-f39a-445d-8f5b-e6d75995c4b6-m0.avro` | 7955 | `9f8c97b665d44b58b0e4df73b9b3668cd8eeb75dbca9c2774f17dd4e7248d318` |
|  | `metadata/9f10a7fd-57fb-499e-9471-10e0ecf41b33-m0.avro` | 7865 | `2780f3585f8b7471f45dc96a11034364de3466cc64845ff3014bae46af087517` |
|  | `metadata/snap-3058094349975032504-1-668dbbd5-f39a-445d-8f5b-e6d75995c4b6.avro` | 4766 | `2f00854214c777e736498fe2992272595966401191f0477418768e65f0d142da` |
|  | `metadata/snap-6825234479002165805-1-9f10a7fd-57fb-499e-9471-10e0ecf41b33.avro` | 4847 | `d3d9d8dbcd79d529537181ce766abd30be3d963ea696cadf112db884e7c20bd3` |
|  | `metadata/v3.metadata.json` | 2924 | `99a7242a1128474f534aa41e252d8a0d2e96de40db54b989e18562d1c42c9e25` |
| `initial-default.zip` | Z | 10067 | `85ba2246a79ddd13e474998e24cb562b0b4db89b0bb49764445c1f67fcbf3b42` |
|  | `data/a.parquet` | 683 | `8400ec8ad2c296768b741a56c58df2a394210dc68b4070a1e0c597e7ab50eb0a` |
|  | `data/b.parquet` | 1552 | `6d487ac7732ef41170a3a5ded31e506c2f36da8894e556524d65b091576c6e5f` |
|  | `expected/scan.json` | 371 | `d6e9030d457c7eeb7d8b67165005174cd87ad1ea344af17f857fc918cc6b90e8` |
|  | `metadata/46d105ec-bb75-4543-9a28-05867759d48c-m0.avro` | 8120 | `e616ba690ed5b94f0be55636d8c5e24332ffc4b8be822432b4d9d529f6e0a4cc` |
|  | `metadata/b2fb1500-53c2-48ca-b5c8-23971f032fbb-m0.avro` | 7837 | `654d3288f5c474587c3015da834f7caa03382bb585d4f67cd38fdd038162de20` |
|  | `metadata/snap-2708989935476517968-1-46d105ec-bb75-4543-9a28-05867759d48c.avro` | 4846 | `1701cd417e258f325b81dbbd2e107e69683648c04f0c1a408bbf01877eb54e12` |
|  | `metadata/snap-7626888009233711198-1-b2fb1500-53c2-48ca-b5c8-23971f032fbb.avro` | 4765 | `08f4a75b373618f19a007786014f01360ea98adb8136c5a09c7195bac4047216` |
|  | `metadata/v5.metadata.json` | 3967 | `285ebfb9d806b069cbf4c57ca0b12d720d5e001ab603d547b2e64a59ea22e692` |
| `row-lineage.zip` | Z | 9213 | `f61dcbf08efdab74a65b9a49ab5e26865b7bfa0ca0588b619d8160eef17e7891` |
|  | `data/appended.parquet` | 882 | `9ac7df161897cbc2a7bcd5b2a395847790e268d56abc19a7e12dbbf847d8456e` |
|  | `data/stored-lineage.parquet` | 1789 | `b67b167d7d14bdca3cd0a5731f40bb5c2c46133482a3caeae6283030d47b6f5d` |
|  | `metadata/00000-4ad7236f-0e4f-443e-bde8-a21090418239.metadata.json` | 736 | `03b69c9c7f1a408caf0b6d525bc86d466629a01e7520209177893a926b476901` |
|  | `metadata/00001-v2-append.metadata.json` | 2197 | `840d4065bd6d4099af087d1fd03ec2f3453d1670a6a99d872d4a56ed5ad9139f` |
|  | `metadata/00002-upgraded.metadata.json` | 2419 | `18ca0c6a8fff6717cb7415ed34e3024e8ebc1f9ec74d32cd629fb6a0b197db4d` |
|  | `metadata/00003-v3-append.metadata.json` | 3485 | `212895a4169554e64e5a73cb815364c9fed71e21cb4eef93220402c253f1674a` |
|  | `metadata/appended-m0.avro` | 4906 | `b3930a8fa42036342ab4c8e1cfe4ad303eef99a29aca2a4bcc803cf3e27f710d` |
|  | `metadata/snap-1111111111111111111-stored-lineage.avro` | 1771 | `98e06b1fdfd765bad1f499d7622f37120e3fed7d4992f811ae8b9292cc76c3bc` |
|  | `metadata/snap-2222222222222222222-stored-lineage.avro` | 1923 | `fecd93c871f75b0557075063e66a1288a013961305727054b9e1670ac720b79c` |
|  | `metadata/stored-lineage-m0.avro` | 4220 | `616386a14908436d933a8982047baa94487f741e90e78d8773680db032889dd8` |
| `typed-defaults.zip` | Z | 11715 | `309c47a737c1e48e6147a965dcca1cdae36c842a1735e4a6f002040650ca0eb6` |
|  | `data/00000-0-0bb8c58e-4fbc-483f-af6d-0e2f896179a2.parquet` | 553 | `58c7f7307ee5f8a792e577d3fc1787867538793da7c3b10a143a7dda6ea4df32` |
|  | `data/00000-0-f1823874-113e-405c-b412-f75145620823.parquet` | 5561 | `37ab7b37637ed196b2d3ca403e95937d0d138dceb9cc58a68bf9398987d21ed7` |
|  | `metadata/00000-d099e962-c779-4b0d-84d3-bfca774862f4.metadata.json` | 686 | `1850c634892e17e283d1ae87457ee59f988919e56f71bcddcdd1cfee7c8ebcf9` |
|  | `metadata/00001-af871980-15f9-44a3-9761-ba6ac5225b74.metadata.json` | 1568 | `7a7f710942de1e6c5aa5abc5bce69d4a46c7681862fab8d91e610fd46af22bdf` |
|  | `metadata/00002-2d907d9d-0f96-4bf3-9548-edfd9194704c.metadata.json` | 3710 | `2db34f287d7a3cae36dc5c262718b3116ce0b5599b424db2a75b9c7db1f3445d` |
|  | `metadata/00003-3f1801a5-7dfb-4072-b14a-39cd12f9279b.metadata.json` | 5817 | `8e5485e81a06298c262070ba3cdca8090d771564de0cff4ce7c90378854f09b8` |
|  | `metadata/0bb8c58e-4fbc-483f-af6d-0e2f896179a2-m0.avro` | 4267 | `91e79993dd52aefaa421fc66bd43dc9079a3540129d6245cf60ab925d8f5218c` |
|  | `metadata/f1823874-113e-405c-b412-f75145620823-m0.avro` | 6408 | `6478b92884d5bc9c858e9b485a34f4cf597189e571e97d40efabf24a74073fde` |
|  | `metadata/snap-1915606074736806848-0-f1823874-113e-405c-b412-f75145620823.avro` | 1989 | `d37d5d91fcfcfec31e7c39775b1ee8ba93050428bd04ef78b465f26d73120b50` |
|  | `metadata/snap-8904642012249016277-0-0bb8c58e-4fbc-483f-af6d-0e2f896179a2.avro` | 1816 | `69d6207bd78e604d5ab76a133e37183099618480eb48b41540dd0de74d490559` |
| `variant-shredded.zip` | Z | 5836 | `61e1378002796b990257942ed7f1a50ad9c3c91a0ab117c2f4b02b375d1b36bd` |
|  | `data/00000-0-42537337-26af-4c9c-a78b-7301ef5beec2-0-00001.parquet` | 1287 | `0df9dcad2ad6fc930a4f61ba473050cba76ba27826228567cae2b663f37c9385` |
|  | `metadata/050b85d2-7f8f-4a03-b596-2fbcf1df1932-m0.avro` | 7847 | `bc52ab0531e9389fb161464aee022786fa8b3cd1b456a3a3f7ebe3c4f025d1ca` |
|  | `metadata/snap-452835618148028490-1-050b85d2-7f8f-4a03-b596-2fbcf1df1932.avro` | 4731 | `ebc29880697483cceaf40d9c1e15700d05796053b9563e1d21a555d723cc8502` |
|  | `metadata/v1.metadata.json` | 794 | `ac2f52efc1d1f2e792d4da02c1dc24eeaeefcddff69df44c466191f34acbbfcd` |
|  | `metadata/v2.metadata.json` | 1884 | `4b3a8b8de062a1d2fbabd1947659cbbb30a6f651a6a11e1d7bb7201abe6e1c00` |
| `bitmap-count.zip` | Z | 15036 | `4112d96aff6ec9cab24ac4351365eda909bdb12801bcd91e8dddc1d672aa8158` |
|  | `data/count_huge.puffin` | 443 | `5b9a2ed167ead8f34bcb6c3c1c4e20723707d396c60a01d61aaf0355d3943ba6` |
|  | `data/count_negative.puffin` | 443 | `3ba66f313abf5509e8d0ae1869d3fdaa0d70a94b13da547c9f86bba3fc526d98` |
|  | `data/count_truncated.puffin` | 443 | `42b716745298c74106d641002670b871617efa17a0dfbdb234488e233a8fa5fe` |
|  | `data/valid.puffin` | 443 | `a17b848238b3eb23cbefc6e24870ec11856fd8a69d9327812334fe7bd4e99218` |
|  | `metadata/count_huge-m0.avro` | 4984 | `d19e1737a62f5254253a059ec890df524722233a94b05452b5818df51af1e64e` |
|  | `metadata/count_huge.metadata.json` | 2666 | `72a36cb7425fb57aa48db8c092e81fecbc5d54e855858288ff285940ee84a8fb` |
|  | `metadata/count_negative-m0.avro` | 4987 | `5c698aac95a7cd7edd34f75f38fe4bc43fc3a8c4039065a0da790ffab6ac52f8` |
|  | `metadata/count_negative.metadata.json` | 2670 | `bb66a93160f81fd8323f0054f5fd84d09c3ef7dcac7553cfef6cb672f14b221b` |
|  | `metadata/count_truncated-m0.avro` | 4989 | `2a7a51ab54973d41d87ae4f1378721c40aeb62d22b59f2aa82bde37abd43e7e8` |
|  | `metadata/count_truncated.metadata.json` | 2671 | `e8d2caff3d171ee9e944a6578c545eebff7e27c3fc99bdb39a41a75c72ebd56b` |
|  | `metadata/snap-count_huge.avro` | 1957 | `dfd83daee85ac6d06e4974c38772ae15ff226ef37201a0d8331caa7a77778e34` |
|  | `metadata/snap-count_negative.avro` | 1960 | `b851d3096883df73a730facb8beee8388f756f9c63f00a4ca7a5225c64812819` |
|  | `metadata/snap-count_truncated.avro` | 1962 | `6199f5dad493b1de16afe7d069dc366c3b9329381fa74e8a2f1e48cf9bb834cc` |
|  | `metadata/snap-valid.avro` | 1955 | `8305a44a7ae9cd5e994ff1f69c2e9484b6095599352e1a4a2f9c8714aed9d6ba` |
|  | `metadata/valid-m0.avro` | 4981 | `6954e3c79e2819cf05a5ee9b3eff8329cb1a7df79b682dced2d7b861cf143d2b` |
|  | `metadata/valid.metadata.json` | 2661 | `160640d0be75751856d0fe72105dbdd6cccd0c5c97fd0b38fc7c5777661cc56c` |
| `bare-vector.zip` | Z | 8126 | `953417192c2383cf12a724a732174557621dc5c45696d22f9aea94bdf8763a52` |
|  | `data/00000-0-cac6cfea-266f-44f8-9a3a-70dd8fb68014.parquet` | 928 | `9abb627e478edb8aead0d08f0204ad78c2e0700eeb34ec492ab311945f1d2115` |
|  | `data/legacy-bare-deletion-vector.puffin` | 42 | `1775aa24e5df69c4bda756a7698dd91c1aa431e59973ec7287e5d4387cd72aca` |
|  | `metadata/00000-b5f70159-508c-4ecc-8606-88e29f41f8e0.metadata.json` | 740 | `a482ef80b7f425e590ddbe60fb51fee6253b9bc87a137debc08d201f2b34127f` |
|  | `metadata/00001-844030fa-6b44-406b-ac35-494fe3c8e4a2.metadata.json` | 1644 | `765826363b054b20705f2a2b1a1e29fa557380508aa23dfd5f2ff98a58ebcad1` |
|  | `metadata/00002-legacy-bare-dv.metadata.json` | 2960 | `005cb3fac1b330d361c086967a3e0fb06d9c2dd8aa799dd91edb8364b1756f07` |
|  | `metadata/cac6cfea-266f-44f8-9a3a-70dd8fb68014-m0.avro` | 4299 | `a9ae8e1599e4c6fc66caa7065698577740eae0da137dddf651e02ab96d94ee8f` |
|  | `metadata/legacy-bare-deletion-vector-m0.avro` | 4970 | `28fbca4dcc7dbd18b48e9880974305c2f5081e8548269358c71c05f4531d2026` |
|  | `metadata/snap-8314182234503896325-0-cac6cfea-266f-44f8-9a3a-70dd8fb68014.avro` | 1803 | `8dc04bd40611831455063a846436182374ea3393766b37da679fc56bce8b4863` |
|  | `metadata/snap-legacy-bare-deletion-vector.avro` | 1943 | `8e93cae5aa44a602e98309ebec64848acf8bf308fdf44a449e44973ed7ee361d` |
| `moved-table.zip` | Z | 10128 | `c5fa233f75dd62051cee2d01b21d83b7cd413dd4404efc989ea4b5d6e039e00a` |
|  | `data/00000-0-078c4780-fb6b-4db9-a190-cd0fc4ca7c4b-0-00001.parquet` | 568 | `4062b332755c89440d5f2d03298892c729575735d77aa53fa07b255fbb9a4d0e` |
|  | `data/00000-2-c56b1e21-828c-40ad-8f7b-739c6cb82dcf-00001-deletes.puffin` | 455 | `2d53d1e8159ccb5d9fba88260504dbc702a72a525a7194450c8de80d363b9a11` |
|  | `metadata/073af702-2bbc-438e-99c4-2061ce3de115-m0.avro` | 7809 | `ff706df45a682f90bd52c53a1968c457739a8ffcd17fe436421b61cc7440afa1` |
|  | `metadata/d7ac1b46-e3fb-48b8-9e55-c7f5e2eee376-m0.avro` | 7775 | `9ef7bba48634d677a2e53c6edf8f28031779f4d4c3ff8474a5d6afa7966ccb9a` |
|  | `metadata/snap-4002122163070166396-1-d7ac1b46-e3fb-48b8-9e55-c7f5e2eee376.avro` | 4741 | `65067f587bff0620d09a55474fd754e5d3aebf3c3ecf25bbaa71e2c153117d43` |
|  | `metadata/snap-4703959501299342508-1-073af702-2bbc-438e-99c4-2061ce3de115.avro` | 4818 | `14fac5ceb16901050208520b4417a833ad67c6f53d53a9fae0505d3def4e0a7b` |
|  | `metadata/v1.metadata.json` | 1718 | `7b79651d54cbd4a04d3b70dc81fcd7d83db991b8ff1a927383adbc4435307925` |
|  | `metadata/v2.metadata.json` | 2730 | `9c9eabd782e135e0dcea23236c560a0f7c1bc3f690e8e8a39db671265f06f8cc` |
| `nanosecond-partition.zip` | Z | 8378 | `39edc64117145a97ab09827afb73a4bd7e4aed154b589632ace4c8192e0f8495` |
|  | `data/ts=1969-12-31T23%3A59%3A59.999999999%2B00%3A00/data-2.parquet` | 682 | `5346dc0a6f9fe5f72f0881907abd7138a3af6be5d41eacf3db9124cb5892a52b` |
|  | `data/ts=1970-01-01T00%3A00%3A00%2B00%3A00/data-3.parquet` | 682 | `74cd709a66935e2d80690359a5991ff94cd084702242b064c0c5b093bc8e01ed` |
|  | `data/ts=2026-10-09T10%3A00%3A00.123456789%2B00%3A00/data-0.parquet` | 688 | `8f45487d19313a1036448bb9f31d27ccc9153f8e1d58a8d072ad30134bec9e11` |
|  | `data/ts=2026-10-09T10%3A00%3A00.12345679%2B00%3A00/data-1.parquet` | 688 | `60b843d82b27dd1feb4e3914cd3f5eaa72de10fec3e9448dd2257dae33a4aa83` |
|  | `data/ts=null/data-4.parquet` | 623 | `b228a409e68025f53a24fef6b0f14d8380f46b48b0e6d6ce5b31e15d3a020a56` |
|  | `metadata/00cdaa8f-eb30-4339-9d05-66520b95be32-m0.avro` | 8260 | `5d50d078d3f52251e01dd6aa8c91ceb49e5bec3a4efe3301861ffa2debf35e78` |
|  | `metadata/snap-5711263758080417461-1-00cdaa8f-eb30-4339-9d05-66520b95be32.avro` | 4759 | `36f854f656083810f0f570135b343e41c9f49229205e1995d2dea9ad0d58b6e2` |
|  | `metadata/v1.metadata.json` | 820 | `392a30a83b22dcc7a5b977c2304516f90d176f15213b547010caf2328362d642` |
|  | `metadata/v2.metadata.json` | 1785 | `2eaa1438564279fd79b7fc66fa4bb13d2f4d11ee97aec39c3bbc2cc69ba28e47` |
| `encrypted.zip` | Z | 16676 | `decb342676067b6369aedaa25a67dd3d1b338db34221180bc526b69f06ff0418` |
|  | `data/data.parquet` | 1787 | `dd233f3bf8f61775b96cb74b71e074f3ac5b1d2ec823d66e4cb05d65600ea3ba` |
|  | `metadata/f5af8c88-9b9a-457b-aa1a-876a819103c2-m0.avro` | 7881 | `7565e36ef5240d83086b4ec434d945c07966420ebc187d63a8d77c00a12f63a8` |
|  | `metadata/snap-6072362882484064684-1-f5af8c88-9b9a-457b-aa1a-876a819103c2.avro` | 4815 | `ed7760dbb88228cad563675e894f164e9fbd1deb10d74b9fb956c873bc102fea` |
|  | `metadata/v1.metadata.json` | 772 | `600bfa9bcbebc6636526d8a6346494d6588ee4a7f6126c5754850336fffdd5af` |
|  | `metadata/v2.metadata.json` | 2188 | `73ca2ec5f602f2fe2dec4a440a6508e15ce1740902d8c47d9c24257d5548c21b` |
| `variant-values.zip` | Z | 8563 | `ba594ad112234b401f066035da964259013605283332170b87aa9dfa8c5523a0` |
|  | `array_empty.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `array_empty.value` | 3 | `3e4479e6b5a0a3bed1440325ca4bb09327a1dfb39c28bdd59de53a687ade0105` |
|  | `array_nested.metadata` | 23 | `d494f5a7369186062738b4ece7c1d53b51123319852b883e4ee9ebef205ae81e` |
|  | `array_nested.value` | 75 | `5b1ade82c413b49ab8c50ff44af730da29af531831f4d1562389bab724cdf838` |
|  | `array_primitive.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `array_primitive.value` | 15 | `e4e45fc4a17df3b6db5944f565d5784d27f12ea6d1284c5b0c6f836b9be7f268` |
|  | `long_string.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `long_string.value` | 157 | `64e654bf013431e38d85e874d2e0b5494ed2958648de285d307c2b47483cbf7a` |
|  | `object_empty.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `object_empty.value` | 3 | `070b13c004e9475fa155cd84d90de9f87db1b7dea6707329638a6ce66043d246` |
|  | `object_nested.metadata` | 83 | `9120faa224875c2339aa76ab0dfddc8d1308739f1c4ae7b0bafaf9be0a404f69` |
|  | `object_nested.value` | 79 | `6da7527631ad667cac2c5c2f40a29455bf6a284c7048bfd4b1c1ccda7f353e7d` |
|  | `object_primitive.metadata` | 105 | `5e35df97b7f8b7ff359c205cec59387de123e72c7141112161e8b3304bd680d5` |
|  | `object_primitive.value` | 66 | `1a045a2d46205752170300db2020b1c7ca251728c1e9c3d45f187bd380d8077f` |
|  | `object_wide_offsets.metadata` | 14 | `e03b80ca1d4128dbcfeeb91eeb97acc9f02b19a2fc0dcb4f4509e7e4b5973f4e` |
|  | `object_wide_offsets.value` | 317 | `515a4c6f8fbc09eecb5df6cb2dbdda988178b599d70189d1d33b385757f4c897` |
|  | `primitive_binary.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_binary.value` | 14 | `ffd20a8947e678a7a36de9dc3d5098f1558afe4e7eabdfe806ea6b253f526904` |
|  | `primitive_boolean_false.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_boolean_false.value` | 1 | `beead77994cf573341ec17b58bbf7eb34d2711c993c1d976b128b3188dc1829a` |
|  | `primitive_boolean_true.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_boolean_true.value` | 1 | `e52d9c508c502347344d8c07ad91cbd6068afc75ff6292f062a09ca381c89e71` |
|  | `primitive_date.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_date.value` | 5 | `bfa3ecd88029e852f08868dff31038b076de23b168f74174e1c813470447b04e` |
|  | `primitive_decimal16.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_decimal16.value` | 18 | `9e638154a35e81459760d771d5afb6e824f8432a72154f65f344a8eefedb1708` |
|  | `primitive_decimal4.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_decimal4.value` | 6 | `932a6e0c42e914d612d1227078e26e368dac469de5273197107a2bdd8c04ecd0` |
|  | `primitive_decimal8.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_decimal8.value` | 10 | `0084641dc9c271101bfe5816b017e473f1feb89a8412657896919a36283e6091` |
|  | `primitive_double.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_double.value` | 9 | `ae8adfa4297b2ebd8d42bad0ccda64a3711f46a3c0ab7887a2e8886b041f0912` |
|  | `primitive_float.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_float.value` | 5 | `e99508d6d994a387312c65def1dad44478faa2cc7eb7eba1884c9d6dc9149df3` |
|  | `primitive_int16.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_int16.value` | 3 | `549a497b7d29b50c81616dcb0afb4b6f1e559c11bf93d3ca239f79ebc0a46cb9` |
|  | `primitive_int32.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_int32.value` | 5 | `f72bb84e90a0a962216c12b8e7f544a4ccb48b572f39447d6a867414469b62cc` |
|  | `primitive_int64.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_int64.value` | 9 | `f65fbda4602f3d25f0a98f85eaa6288180867ea733d7b4cd8e82dee21af88b9a` |
|  | `primitive_int8.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_int8.value` | 2 | `0281e6999abfc896fc367851578284a2779f100759c1f0c42565bd3f2c76de49` |
|  | `primitive_null.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_null.value` | 1 | `6e340b9cffb37a989ca544e6bb780a2c78901d3fb33738768511a30617afa01d` |
|  | `primitive_string.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_string.value` | 179 | `9ad3b243c61a9628e1a5f4382035d8578f8f2be3e01740bc3982c30707228eb8` |
|  | `primitive_time.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_time.value` | 9 | `d596fbc22d915cd346adde686931ca52e0780de78b1e5ef33acbd10c070b5aab` |
|  | `primitive_timestamp.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_timestamp.value` | 9 | `c6f9fe425f7b5d49c8b0332619e686911e142ea32315cc70d9210a7548dd1a8a` |
|  | `primitive_timestamp_nanos.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_timestamp_nanos.value` | 9 | `0820342d79b072d7baff856a21daaafd2771d0755fbb27f98d03b125ec5b9ea7` |
|  | `primitive_timestampntz.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_timestampntz.value` | 9 | `26ee08428bbe6008f32ff80969e9e47f6b484114ea5e963b3c092681f41cf217` |
|  | `primitive_timestampntz_nanos.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_timestampntz_nanos.value` | 9 | `42d836a6ce976263da94a75337fdc7c01a6b830938652314fe26e82a41c90a7b` |
|  | `primitive_uuid.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `primitive_uuid.value` | 17 | `0ded7a4686fec35696a1842075e389a24be363878e966b31532b731f051f7316` |
|  | `short_string.metadata` | 3 | `fb50dc0717ff266cf9baf82b1ce7a1c2ef6d9247859680b11a19fb7077f5f222` |
|  | `short_string.value` | 38 | `a79afff8eca5910f49304251a99930961be33c59d8670350425c451c2c63f025` |
| `bitmaps.zip` | Z | 781 | `b0e5067a73f076531b5f81bc0d7f80888ada836c618ac82a9aefce89641bc199` |
|  | `all-container-types-position-index.bin` | 94 | `98f569f1e0dfe39d38b83c8b3c852d3ba1e7fd8179bb4da19dc94f5318ec70ae` |
|  | `empty-position-index.bin` | 20 | `934731946f34f526bfa6b0d19c5144c189773a5f3f783f79891a8e990e9fe2ed` |
|  | `small-alternating-values-position-index.bin` | 50 | `c8237ab02ae9715deaf351114962ffc73fdfea63d8e74b7815de4e6f40993112` |
|  | `small-and-large-values-position-index.bin` | 56 | `45561868f486e4ebdba263e6ab5478f3eb52d372998883939fd64d385a68bf0e` |
