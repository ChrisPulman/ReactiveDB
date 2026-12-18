# UNPIVOT output shape

UNPIVOT binds its output columns before reading rows. Retained fields keep their declared types, the name field is VARCHAR, and each grouped value position reconciles its corresponding source declarations independently. This metadata remains available when the input is empty.

INCLUDE NULLS preserves groups containing null values; the default excludes a group when any selected value is null. Output groups retain their specified order.
