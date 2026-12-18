# Column metadata compatibility

An empty encoding inventory is accepted; page decoding validates the actual encoding. A dictionary offset of zero means no dictionary. Zero-value dictionary-only chunks may omit a data page using offset zero, while their dictionary bounds remain validated. Negative offsets, reversed page ordering and footer overlap remain invalid.
