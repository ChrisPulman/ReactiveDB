# Parquet field identifiers

Use `ParquetField.Scalar("customer", typeof(int)).WithFieldId(42)` to write the optional signed 32-bit schema identifier. Struct, list, map and child fields accept the same method. Synthetic repeated wrappers have no identifier. Copies made by `AsRequired` preserve identifiers. Existing schema metadata queries expose these identifiers through `field_id`. SQL projections continue to bind by field names.
