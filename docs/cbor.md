# CBOR

```csharp
byte[] data = Prism.ToCbor(person);
var copy = Prism.FromCbor<Person>(data);
```

Prism uses `System.Formats.Cbor` with strict conformance. Text-key maps and definite-length arrays correspond to JSON objects and arrays. Byte arrays use native byte strings. Integer values use native signed and unsigned values or tags 2 and 3 for big integers. Fractional values use the decimal-fraction tag 4 with an integer exponent and mantissa. This preserves high-precision decimal data independently of binary floating-point support. Negative zero uses an IEEE float encoding. Reading accepts native Half, Single and Double values. NaN and infinities written from CLR models use string spellings.

Indefinite containers, non-string map keys, tags outside this set and trailing items are outside the supported profile. Generic CLR dictionaries with non-string keys use a definite array of key/value pairs. JSON, XML, YAML and TOML conversions expose native byte strings as base64.
