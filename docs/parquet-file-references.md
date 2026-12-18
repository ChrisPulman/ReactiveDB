# Parquet FILE references

Present FILE groups require inline bytes or a nonempty URI. Offset and size must be nonnegative; offset requires URI and size, and size requires URI. Null groups remain null. Relative and absolute URI strings and inline bytes are preserved; reading never opens external resources. Metadata remains unchanged. Invalid references throw FormatException.
