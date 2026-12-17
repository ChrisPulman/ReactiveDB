# URL component encoding

`URL_ENCODE(text)` percent-encodes UTF-8 bytes, preserving ASCII letters, digits, and `-_.~`. `URL_DECODE(text)` decodes valid percent escapes and requires valid UTF-8. A plus sign and malformed percent escapes remain literal. Both functions return NULL for NULL input.
