# Extract a calendar field

Use EXTRACT(year FROM expression) or EXTRACT('year' FROM expression) to read a field from a date or timestamp. The source can be a nested scalar expression. Field names and null handling follow date_part. Unknown fields and incompatible values raise a format error.

For example, EXTRACT(month FROM DATE '2024-08-19') returns 8. EXTRACT(day FROM NULL) returns null.
