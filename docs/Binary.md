# Binary SQL functions

Use encode(text) to create a byte array with UTF-8 encoding and decode(bytes) to read UTF-8 text. Both reject malformed encoding. octet_length(bytes) returns the byte count.

to_base64(bytes) and its base64 alias return encoded text. from_base64(text) returns a fresh byte array and rejects malformed input.

The || operator concatenates two byte arrays into an independent byte array. These functions and the operator propagate SQL null.

SELECT decode(encode('hello') || encode(' world'));
