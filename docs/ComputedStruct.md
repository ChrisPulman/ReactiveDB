# Computed struct projections

CASE, IF and COALESCE preserve known struct field metadata. Expand a computed derived column with s.* or unnest(s), including recursive nested fields.

Fields are resolved case-insensitively by name. Known branch schemas contribute their fields in first-seen order. A missing field or a null selected struct produces null.

Branch evaluation remains lazy. Derived columns materialize their selected struct once in the inner projection; outer fields read that stored result. This feature targets derived columns; direct conditional UNNEST operands require separate binding support. No mutable per-row cache is shared between concurrent queries. A selected scalar cannot be expanded as a struct and raises FormatException.
