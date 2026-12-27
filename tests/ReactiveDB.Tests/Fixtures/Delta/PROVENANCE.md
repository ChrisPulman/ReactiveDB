# Delta Lake fixture provenance

Each ZIP file contains one table or one set of values from a public repository. The files inside have their original bytes. Only the ZIP container was made here, and `Z` in the last table is its hash. Files that the tests do not need were left out. The tests that damage a fixture change it in memory.

| Source | Repository | Revision | License | Writer |
| --- | --- | --- | --- | --- |
| A | https://github.com/delta-io/delta | `4ccec46cf9920cd9af088368ff69d144acab571c` | Apache-2.0 | Apache Spark with Delta Lake |
| K | https://github.com/delta-io/delta-kernel-rs | `bfa35448832c3a2abc28e0b7d4ade4a26caee4e7` | Apache-2.0 | Apache Spark with Delta Lake |

| ZIP file | Source | Path in the source | Content |
| --- | --- | --- | --- |
| `multi-part-checkpoint.zip` | A | `connectors/golden-tables/src/main/resources/golden/multi-part-checkpoint` | Classic checkpoint in two parts at version 1. |
| `v2-checkpoint-json.zip` | A | `connectors/golden-tables/src/main/resources/golden/v2-checkpoint-json` | V2 checkpoint as JSON with Parquet sidecars. |
| `v2-checkpoint-parquet.zip` | A | `connectors/golden-tables/src/main/resources/golden/v2-checkpoint-parquet` | V2 checkpoint as Parquet with Parquet sidecars. |
| `mapping-by-id.zip` | A | `connectors/golden-tables/src/main/resources/golden/table-with-columnmapping-mode-id` | Column mapping mode `id` with nested columns. |
| `mapping-by-name.zip` | A | `connectors/golden-tables/src/main/resources/golden/dv-with-columnmapping` | Column mapping mode `name`, partitions, deletion vector files and a checkpoint. |
| `vector-file.zip` | K | `kernel/tests/data/with-short-dv` | Reader version 3 table with one deletion vector file. |

The inline deletion vector in `DeltaDeletionVectorTests` and its deleted rows (3, 4, 7, 11, 18 and 29) come from `kernel/src/actions/deletion_vector.rs` in source K. The pair of an encoded identifier and a file name in `DeltaLogFixture` comes from the Delta protocol specification.

The logs, checkpoints and bitmaps that `DeltaLogFixture`, `DeltaCheckpointTests`, `DeltaColumnMappingTests` and `DeletionBitmapTests` write are made by this repository for error cases. They are not independent. No independent fixture was found for a table with an inline deletion vector or for a sidecar that is damaged.

The Apache-2.0 files keep their license; see [LICENSE.txt](../ParquetDecimal/LICENSE.txt). Copyright notices of the sources: Delta Lake, Copyright (2021) The Delta Lake Project Authors; The Delta Kernel Rust project, Copyright 2023-2024 The Delta Kernel Rust Authors.

## Hashes

| ZIP file | File | Bytes | SHA-256 |
| --- | --- | ---: | --- |
| `multi-part-checkpoint.zip` | Z | 15493 | `f29d8beec089a8debd2e93efe3553e5060fa507ff06b4f3a45a69c915a348cbe` |
|  | `part-00000-7f49f4e3-2c9c-4ea7-b6c3-42c9a6fc6070-c000.snappy.parquet` | 478 | `c1b265caf2083800b92ab8314ce8e2d16c327f13688f2faf48a8faa5b7fd24e9` |
|  | `part-00000-e3cd9d97-2f4e-40c4-825f-8ecf456540b0-c000.snappy.parquet` | 491 | `2a1881a5bd112df6e7b0c5e059241f3c1525a5cd7d4e540c852f9a277ad2eef4` |
|  | `part-00001-a5222079-1b7e-4bab-a747-ccc4f88b9915-c000.snappy.parquet` | 496 | `8a01ac674abcb3c385d75d2f96cf0dde2aa8cfe76494941161cd5c698d11f329` |
|  | `part-00002-3a12664c-2859-4236-b718-6c9e03f6496f-c000.snappy.parquet` | 494 | `eb896a8c8b2fa26fd29326cdb63e19a5307f6ecbba5d0097b963d4b011e7d6dd` |
|  | `part-00003-1bb5a769-f4c6-4672-a94a-68ed6788ca78-c000.snappy.parquet` | 491 | `7e4c70aa4fdc47561cc8166de6bb897c5f0efb1d35864c564fd43e697e8f3adb` |
|  | `part-00004-b7080e6d-bc43-43da-becf-7c9bedffee68-c000.snappy.parquet` | 491 | `95f029ea84c9b201dd49be949db978d5e71caee89939d5cc927ad9e33c880ecf` |
|  | `part-00005-a0ce8d21-d9b6-44b9-803b-a4085a4b43cd-c000.snappy.parquet` | 491 | `48a817aacd74038f3f6449d5d9586b18989dd0c0f7184812375943daa5b7b67b` |
|  | `part-00006-9093b02c-22e2-4505-bb37-104a4825137f-c000.snappy.parquet` | 496 | `2a5a473090de6cdca4382538550e3728e48b887686772d128b347c16237a3dde` |
|  | `part-00007-8cea4b0f-450b-444f-936d-e2695b1adca6-c000.snappy.parquet` | 489 | `4b0f137bfa799739f906a24b21b20aa928386988c7a574a8890258b265d07a69` |
|  | `part-00008-470c16a2-bd1d-45e5-9cfc-5741ba5b57e1-c000.snappy.parquet` | 491 | `0c1664e0766deacb123a13dcb539feddceb4477f4b087857245c3ba3abf64196` |
|  | `_delta_log/00000000000000000000.json` | 994 | `41e1d40a99c4646f01f757bd730cc411cdea91bf83f0178dff521f8479c39279` |
|  | `_delta_log/00000000000000000001.checkpoint.0000000001.0000000002.parquet` | 15741 | `9b80f0c6b96abb92a283020519283610e3690a34dbda6f937f62cdd727f27eca` |
|  | `_delta_log/00000000000000000001.checkpoint.0000000002.0000000002.parquet` | 14758 | `5861f3421896aec86deb6041419f1e8d12b3b57675a8621dd2d44e416846affc` |
|  | `_delta_log/00000000000000000001.json` | 2855 | `8456548cb547d4d5f4ec322bb0a83ca07416646197de0c9b36b75678fc900414` |
|  | `_delta_log/_last_checkpoint` | 4730 | `af36d591de0af49f8f9da687b340388285ee4692e6dec065e9691e6bf5cc363e` |
| `v2-checkpoint-json.zip` | Z | 10668 | `0da5355e993d0dbbcc87729ea8dee33bb4321e8137916e627791a4e6ce858581` |
|  | `part-00000-240b5dd6-323b-4f74-b6bc-ab9fdcacc630-c000.snappy.parquet` | 485 | `945e1698a639062cddbe064bb3ed957c3afd0caef0dfc7dc4537460b958af8c5` |
|  | `part-00001-534ea355-2edd-4046-8d49-d932469170c7-c000.snappy.parquet` | 496 | `1abaf8828cfd7a59887e0293b5e8f8b51b99da95df1261a15ee745581ea44155` |
|  | `part-00002-4438bc9d-9c60-4dd2-9343-574743ea4ca8-c000.snappy.parquet` | 486 | `ebb2eb2b2dbe159ff164d138233e20ed85f290d539a1a03be08078808177ba17` |
|  | `part-00003-ae431d66-23d5-4dc7-b961-136ce33e63da-c000.snappy.parquet` | 485 | `4f4d7833182bf9ac7b4dcb744561dab6a09f7715e76c17c17f8042d10fbbf498` |
|  | `_delta_log/00000000000000000000.json` | 785 | `7de8a068c24e55230947997cc54d7507188c8e77fea38a8604318be39bc7641d` |
|  | `_delta_log/00000000000000000001.json` | 854 | `96d99990de00f7a65b8a8b968d72095ffc67054db746963bfadb6035a853b81c` |
|  | `_delta_log/00000000000000000002.checkpoint.6374b053-df23-479b-b2cf-c9c550132b49.json` | 891 | `e76c8a3478b6eff9012f191ee6051b9a341a9d6212e422778f98738ef387d263` |
|  | `_delta_log/00000000000000000002.json` | 1475 | `4a77ab6a70ca7486f08a67b882020ab2cb373a392311ce51e4033734c555bb60` |
|  | `_delta_log/_last_checkpoint` | 1161 | `e20d9adc00870d8779ecca39ae984249ba3ca40a3a2ae498a61c6f1931bccfe6` |
|  | `_delta_log/_sidecars/00000000000000000002.checkpoint.0000000001.0000000002.bd1885fd-6ec0-4370-b0f5-43b5162fd4de.parquet` | 9367 | `70a544a05acf7123ffc16463b9ac5fbf993fe80e794075d8d0a08a36619400c8` |
|  | `_delta_log/_sidecars/00000000000000000002.checkpoint.0000000002.0000000002.0a8d73ee-aa83-49d0-9583-c99db75b89b2.parquet` | 9296 | `2616e631d4f1c9826bb293300bc2970885c7ea83449871073961f98be9bdbfaf` |
| `v2-checkpoint-parquet.zip` | Z | 14579 | `27aca0feaec614d082f5b7d6f60bf3ef380178e073765e5bf44386e5487264c7` |
|  | `part-00000-485b0fff-1c7b-4f14-92e9-a72300fcdf88-c000.snappy.parquet` | 485 | `945e1698a639062cddbe064bb3ed957c3afd0caef0dfc7dc4537460b958af8c5` |
|  | `part-00001-f7a80035-0622-431e-832e-a756c65cb2a5-c000.snappy.parquet` | 496 | `1abaf8828cfd7a59887e0293b5e8f8b51b99da95df1261a15ee745581ea44155` |
|  | `part-00002-5754df9c-5a25-43a6-947b-f27840fddb1a-c000.snappy.parquet` | 486 | `ebb2eb2b2dbe159ff164d138233e20ed85f290d539a1a03be08078808177ba17` |
|  | `part-00003-6ab7bbbb-e14d-4fa3-8767-06b509e0a666-c000.snappy.parquet` | 485 | `4f4d7833182bf9ac7b4dcb744561dab6a09f7715e76c17c17f8042d10fbbf498` |
|  | `_delta_log/00000000000000000000.json` | 785 | `79e6e67e5671c4b08e05866f6f7d1ccf992b85bb2627e3f333cab809b50ea31b` |
|  | `_delta_log/00000000000000000001.json` | 854 | `58ebbc1cd650441097773b993b5fc8211b9acf149dd4d92fc0da87e05a4d15a0` |
|  | `_delta_log/00000000000000000002.checkpoint.e8fa2696-9728-4e9c-b285-634743fdd4fb.parquet` | 18634 | `d11465360eeb80df947d55ccc6d961abe6230c602cde11423f383f0d890ef5ba` |
|  | `_delta_log/00000000000000000002.json` | 1475 | `1b28a79b2b248477c3cf8020368483daf5703e918d8fc866a4e6c6f2e8d69e35` |
|  | `_delta_log/_last_checkpoint` | 6760 | `6ccf416fd8e44bd6fc15abb4f224fcf6b031f94de52d9fb7ff5f75e716ac6f79` |
|  | `_delta_log/_sidecars/00000000000000000002.checkpoint.0000000001.0000000002.055454d8-329c-4e0e-864d-7f867075af33.parquet` | 9268 | `14afd2480518d88a073be4897db70b4a49998d50aa884cd237a975ebb150bdf0` |
|  | `_delta_log/_sidecars/00000000000000000002.checkpoint.0000000002.0000000002.33321cc1-9c55-4d1f-8511-fafe6d2e1133.parquet` | 9367 | `01f19b32c885771ceaa21e04e108934a89cbf122289ff9ca27676d117983385c` |
| `mapping-by-id.zip` | Z | 11227 | `cf5178520d55674218824f1feb0601df041be1adbb229b1128fb9c91cb507208` |
|  | `part-00000-37fc7686-b5a9-432d-8cdc-8caa8cf999e5-c000.snappy.parquet` | 17281 | `7c859554d119d148fa704d7c9a2a31ef6e59c02fe87a78bfd2dc2b977efaf136` |
|  | `part-00001-0321adc4-f601-4c9d-bb7c-a0ddf759c7b2-c000.snappy.parquet` | 17743 | `04351275131837bd6bf017780f1460f1ef93868a41ad5abba09ef5ca01f59421` |
|  | `_delta_log/00000000000000000000.json` | 13588 | `6d63c3d81406a0c31043d40523989c3938c94978d701fdc33dc4000e949bb30b` |
| `mapping-by-name.zip` | Z | 43851 | `9831465f8cfc5a39e46e8b007f4a32a2d3534b75aa7ced96dc91cf5c99f368dd` |
|  | `deletion_vector_01c31d5c-23dc-424f-9ca3-35af6cca28f1.bin` | 45 | `aeb8ba62ddbe64228c97ffcb92ffd1c5df543c2ea6596b42214a4b30daa583a8` |
|  | `deletion_vector_10ffbe3a-01fe-457d-95fe-a4a7e1c22c07.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_1e48ba87-5a06-4e67-bc8a-b4453535f6d4.bin` | 47 | `a4e7e6964f4d5271a10b9caae795508bfb293c1be8f74ad0f0aa1a200419a233` |
|  | `deletion_vector_23098751-abf2-45bb-accc-96330eb0e349.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_3f30576a-1330-4838-a747-f9974caf3dbf.bin` | 45 | `aeb8ba62ddbe64228c97ffcb92ffd1c5df543c2ea6596b42214a4b30daa583a8` |
|  | `deletion_vector_470d5e7d-8e6e-4b50-a971-2621195f320b.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_4c00a855-26f8-4515-b15b-dbac35717161.bin` | 45 | `aeb8ba62ddbe64228c97ffcb92ffd1c5df543c2ea6596b42214a4b30daa583a8` |
|  | `deletion_vector_8486718a-9520-4eb1-9025-f0120e548361.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_a04d978f-ae2c-4018-a270-f27ce071fc35.bin` | 47 | `a4e7e6964f4d5271a10b9caae795508bfb293c1be8f74ad0f0aa1a200419a233` |
|  | `deletion_vector_d1a8fb85-3abb-4956-ac4a-1c7fcd9ec4c1.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_d55d3f39-1918-4373-b1b2-0891210ca90e.bin` | 47 | `a4e7e6964f4d5271a10b9caae795508bfb293c1be8f74ad0f0aa1a200419a233` |
|  | `deletion_vector_db3372bc-617e-4c95-a81a-b1a9f8df8417.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_e05cca56-f6ee-487b-aad8-6cbdb94fdfa9.bin` | 43 | `aa23945a1206ddf0f7551d62468a4d5b34d5d9a55c6a89d1ecfa56337a87cdf2` |
|  | `deletion_vector_f0dcc4e8-4c12-4ab7-9aba-048f1fe92b99.bin` | 45 | `aeb8ba62ddbe64228c97ffcb92ffd1c5df543c2ea6596b42214a4b30daa583a8` |
|  | `deletion_vector_f421bb17-ac1b-478a-96d9-63616167c60b.bin` | 45 | `aeb8ba62ddbe64228c97ffcb92ffd1c5df543c2ea6596b42214a4b30daa583a8` |
|  | `_delta_log/00000000000000000000.json` | 14516 | `d914aa13f0679714e54bb4e487cc4c2a06774fea7dd3e48cae6e559c1ed0139a` |
|  | `_delta_log/00000000000000000001.json` | 1726 | `770b96ccc366fce9034c2f4cfa65b1b344afcfc74c166e8082632f8e598935ed` |
|  | `_delta_log/00000000000000000002.json` | 1727 | `7d94bdd7c3840c8238e36c28d8e0dffdec105a7039a901547f1bb757e81cf91f` |
|  | `_delta_log/00000000000000000003.json` | 1727 | `95952d54105b74ed1e40cef9b96014a73c29addcba47fb9f2c6e8d51c932d5d4` |
|  | `_delta_log/00000000000000000004.json` | 1727 | `0b2ab6a7a7cc77963fa1a5b4f6cac5c1478a0ad6f4f2b38d28d2e5c112cd1645` |
|  | `_delta_log/00000000000000000005.json` | 1727 | `a034409bcfde950a0b6116b0a9db46b4b1dac3dbbcb14bbcf0c558e599d4829d` |
|  | `_delta_log/00000000000000000006.json` | 1849 | `705be2b64d1e955bc0762073d79188bc40da2d1ce8305940cedfd0da32327592` |
|  | `_delta_log/00000000000000000007.json` | 1848 | `b4f243ecacb0566b9481015f569a84e37c06bbe28a12b8575edc53cee95cd43e` |
|  | `_delta_log/00000000000000000008.json` | 1849 | `c8da4137ad3bae5e76b7f3a078be45aada6ddafc5a518eadbfc2906967c42a2e` |
|  | `_delta_log/00000000000000000009.json` | 1072 | `d703945113a0c49c19d39f91bce52dfc5dfb042a6db5f02006bb44cd07a6bb39` |
|  | `_delta_log/00000000000000000010.checkpoint.parquet` | 23367 | `120928e0fec37175d239d9ff07730b456c74cc3ff69bd046d973a29cf74b8467` |
|  | `_delta_log/00000000000000000010.json` | 1072 | `f8275154035334b5fae7392d29f99b2c1db4d27ff6dc7fbfb2e9464568b1fe9c` |
|  | `_delta_log/00000000000000000011.json` | 1074 | `37d47c71338d590de878a0be8b5c1b63eccb424fdb15160af97771d0e9233c85` |
|  | `_delta_log/00000000000000000012.json` | 1073 | `e650e3acac2654096474dfd9388e3082aeef7a520fb663f0d2fc8f04fb057076` |
|  | `_delta_log/00000000000000000013.json` | 1073 | `62ced02d8fa1b017d6a80ee494b914132d3d66c703a33f7ff5732b953833123b` |
|  | `_delta_log/00000000000000000014.json` | 1730 | `ef86c2bb7d40cc526f9c574c75cbffd2e65f41f84864aac191a30832a085dbba` |
|  | `_delta_log/00000000000000000015.json` | 1730 | `1f9c50f1e95de472ad0cac25148818b93303c244af32d4117086c06105a796dc` |
|  | `_delta_log/_last_checkpoint` | 4920 | `e190f9c6a6d1c7ff0b1838f913328eb09ff238d5466b8dd353f9a1de9656b310` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=0/part-00000-d1888b8a-150e-4fe3-a397-1514739499b4.c000.snappy.parquet` | 1206 | `a3c8055f38cc94c8be2b1742b5d5d1ebdbf4d3eb644088952e9d8cfaf5996aaa` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=0/part-00001-0e48fbde-daec-44ff-b579-d5c49b6c827f.c000.snappy.parquet` | 1202 | `2f31888729d41c7af82ea3ca16f0fef2eed5a70041cbcb449f955f94edb8acbe` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=1/part-00000-19513938-badc-4bd4-9513-3d043d1491dc.c000.snappy.parquet` | 1206 | `9c1aeca0ffed68896a310842dc0bcc34ceebfa3e4fb3a78455f4e6c9ea115b5e` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=1/part-00001-fb5e7c74-75ab-4bee-8234-400040ae127a.c000.snappy.parquet` | 1202 | `6a69665b588831e4b9251c938e252b6eae4ac3661e489fe0ed76fc48d522127e` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=2/part-00000-3f054c46-7f8f-45f3-a541-25525787b631.c000.snappy.parquet` | 1206 | `5a20362e633564b4d371655b857a4d4964f393cfc6747e1b03a9bab71634138c` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=2/part-00001-4825f848-06bb-4b91-94e8-deb40f05feca.c000.snappy.parquet` | 1202 | `efe5356155d78ae83ae2f6bf9e59f391e801d717028e13f820f4c7351fda6491` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=3/part-00000-1a0ac64e-0ce2-493e-b1b0-6cf15c1988f5.c000.snappy.parquet` | 1206 | `3fddf46db0f35d8467efe3f84d2285f61a9167f7307e4e01562cee395e4670a4` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=3/part-00001-d1fc7b93-6ec3-4c75-8363-ffd8f1f43420.c000.snappy.parquet` | 1201 | `be660775bdee6e6030ab4603bc4b2d3bc51fe8120e3ed9f1a45eb9c4c94bbeef` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=4/part-00000-dbfb557b-b778-454e-bef4-bab9481bcea7.c000.snappy.parquet` | 1205 | `3bdf2b602a7ebac5862a8fcb4d1eac31c4e76f185b9ad95e801fb0706b2daf11` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=4/part-00001-ee7c50c6-4119-41ff-9c0a-285f844e7c31.c000.snappy.parquet` | 1202 | `e21af1ce0a30b4771e8de659f833ff77b8b2a9993afe0e69104ebbfaa712e1ff` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=5/part-00000-6d057276-2da0-45c3-86eb-aed7fd3429b8.c000.snappy.parquet` | 1202 | `6cbbce08c963869ebbf568c545f240563391331a2a2211b9fa2f43559b4be13f` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=5/part-00001-ee535eb0-972e-470f-b705-61884acbbe39.c000.snappy.parquet` | 1206 | `5875bf035365e80a38cb136da817bfafaa9106daecf63600c2c8a1b8f947a273` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=6/part-00000-c0ca807e-59eb-4c84-a67d-c65a2e03c3c5.c000.snappy.parquet` | 1202 | `2faf5b8586d64cc7d46b81a147be0bfad6841ff56d4efa609b26ea8c1fe907c3` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=6/part-00001-8c38a718-ea0d-4ac1-9515-3a6ec23cc86b.c000.snappy.parquet` | 1206 | `bc6766cbdb120d260ed790f1f26a267b43a52e4e911130cfd946ba6cb076e338` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=7/part-00000-12e816f9-daa3-4197-98f2-217a983bdafd.c000.snappy.parquet` | 1202 | `1d06a3ecd20aba1b9c359e83cdf9ed2e5e90810d629508ccb399100a16ae1aa7` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=7/part-00001-e2c8fd65-f478-4738-89f2-b4f63bdc166f.c000.snappy.parquet` | 1206 | `5f685609c9f17f68f22da82b669e3a2a5033e395c5fd6186de6d419a2e2c9737` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=8/part-00000-ee6122b8-1474-4764-8bdf-8f8b95c734af.c000.snappy.parquet` | 1202 | `faf9765e2fc45726a98cfd13dd9099a5d1b9a5f88c23a16f582eed647a94b931` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=8/part-00001-0878dadb-c875-4347-92a3-8739c303d7bd.c000.snappy.parquet` | 1206 | `08739d2612bb77becd0f7c6dc907a525102649969917181925313ad2126606d4` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=9/part-00000-f2e5dc2f-b7c6-4772-85d7-23b273a9e54d.c000.snappy.parquet` | 1202 | `df614dd4d014e6512c3315dc3a4fc01d1beb8cdbabaca4ff133fb87a76d47c98` |
|  | `col-60c949ca-b8bc-4330-b931-b73fb4c60037=9/part-00001-8bbcb266-0863-4b31-adc0-e1c4d1194cec.c000.snappy.parquet` | 1206 | `974a306ef7597ac4aee4cf79326c73916c76746484d0be6b29bc319768a4f26e` |
| `vector-file.zip` | Z | 3293 | `071848a78c8e25c2a4bea407b3a969c1d23d29f1733f50473938cbc3ccfaf217` |
|  | `deletion_vector_ae7177f2-6d17-4ea8-819b-8d62fa2c5469.bin` | 47 | `a4e7e6964f4d5271a10b9caae795508bfb293c1be8f74ad0f0aa1a200419a233` |
|  | `part-00000-8029f411-746c-41c1-a0c1-c5eb867c5d05-c000.snappy.parquet` | 1423 | `f13964c773eca1429758edbc17c63edea4e41c7135f1cbe146453802c8f9e37b` |
|  | `part-00001-24db34ab-bdfe-4814-aba8-c1f34d6d8923-c000.snappy.parquet` | 1428 | `a446c6b7b50bd765b104cb2b277172c8c7e4a79f759269104ec7d3450306bcc1` |
|  | `_delta_log/00000000000000000000.json` | 2047 | `35877644e6831435c17eb3205657988425b88990687b568a71101cb9461c384d` |
