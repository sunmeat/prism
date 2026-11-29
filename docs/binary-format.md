# Prism Binary v1

A Prism document contains a fixed header and one typed value. Decoders receive the target CLR contract externally. Throughout this document, octets are unsigned. Fixed-width numeric fields use little-endian byte order except for GUIDs. Ordinal sort means .NET `StringComparer.Ordinal` over UTF-16 strings.

## Header

| Offset | Size | Contents |
| ---: | ---: | --- |
| 0 | 4 | Magic `50 52 53 4d` (PRSM) |
| 4 | 1 | Protocol version `01` |
| 5 | 1 | Flags. Bit 0 Brotli, bit 1 AES-GCM, bit 2 references. Remaining bits are reserved and must be clear. |
| 6 | 16 | First 16 bytes of SHA-256 over the schema descriptor |
| 22 | 4 | Uncompressed payload length, unsigned |
| 26 | 4 | First four bytes of SHA-256 over the stored payload before XOR, or four zero bytes with AES-GCM |
| 30 | 12 if encrypted | Random AES-GCM nonce |
| 42 | 16 if encrypted | AES-GCM authentication tag |
| 30 or 58 | Remaining bytes | Stored payload |

If compression is enabled and Brotli produces fewer bytes, the encoded value is compressed before applying the payload transformation or encryption. Brotli window bits are 22. Effort maps to quality 1, 4, or 11 for `Fastest`, `Optimal`, or `SmallestSize`. `NoCompression` suppresses Brotli. The reader requires the entire compressed stream to be consumed and the announced expanded length to match exactly. The configured byte limit applies to both representations.

Without encryption, each stored payload byte is XORed with `a5`. The header checksum detects accidental damage. The transformation and checksum are public and reversible. With encryption, AES-GCM uses a 16-, 24-, or 32-byte application key, a 96-bit random nonce, a 128-bit tag, and the entire 30-byte header as associated data. An encrypted document requires a key at read time. A read with a configured key requires an encrypted document.

## Integers, lengths and strings

**VarUInt** is unsigned LEB128 with seven data bits per byte and the high bit set when another byte follows. Encodings must be minimal. A 128-bit value occupies at most 19 bytes. **VarInt** is VarUInt after ZigZag, using `(x << 1) XOR (x >> 127)` in a signed 128-bit intermediate. For example, 0 → `00`, −1 → `01`, 1 → `02`, −2 → `03`, 64 → `80 01`.

A blob is a VarUInt byte count followed by that many bytes. A string is a blob containing well-formed UTF-8.

## Value layout

Every CLR reference type and every `Nullable<T>` begins with a presence marker. `00` means null and `01` means inline. With reference mode enabled, reference types also allow `02` followed by a VarUInt reference ID, or `03` followed by a VarUInt ID and the inline value. An ID is allocated starting at zero during depth-first writing. A definition becomes available to its children when the reader allocates the mutable container or object. A reference must resolve to a previously allocated instance of an allowed type. `Nullable<T>` uses only `00` and `01`, followed by the underlying value's body.

After the presence marker, if the declared contract has registered subtypes, write a VarUInt subtype index. Index zero denotes the declared type. Indices 1 and up select a registered subtype sorted by ordinal discriminator. The rest of the value uses the selected type's body. CLR type names never appear in the document.

| Scalar ID | CLR type | Body |
| ---: | --- | --- |
| 1 | SByte | VarInt |
| 2 | Byte | One raw byte |
| 3, 5, 7, 9, 11 | Int16, Int32, Int64, Int128, native Int | VarInt within the target's range |
| 4, 6, 8, 10, 12 | UInt16, UInt32, UInt64, UInt128, native UInt | VarUInt within the target's range |
| 13, 14, 15 | Half, Single, Double | 2, 4, or 8 IEEE 754 bytes preserving the bit pattern |
| 16 | Decimal | Four 32-bit words in `decimal.GetBits` order (low, middle, high, flags) |
| 17 | Boolean | `00` false, `01` true |
| 18 | Char | VarUInt UTF-16 code unit |
| 19 | String | UTF-8 string |
| 20 | Guid | 16 bytes in RFC UUID byte order |
| 21 | DateTime | VarUInt `(ticks << 2) OR kind`, where kinds 0, 1, 2 are unspecified, UTC and local |
| 22 | DateTimeOffset | Local clock ticks as VarUInt, then signed offset in minutes as VarInt |
| 23 | DateOnly | Day number as VarUInt, starting at zero on 0001-01-01 |
| 24 | TimeOnly | Ticks since midnight as VarUInt |
| 25 | TimeSpan | Ticks as VarInt |
| 26 | BigInteger | Blob of little-endian two's complement bytes |
| 27 | Uri | String containing its original spelling |
| 28 | Byte array | Blob |

A .NET tick is 100 ns. Enumerations use the body of their underlying scalar. Arrays and sequences use a VarUInt count and successive elements. A rectangular or non-vector array instead writes its length as VarUInt and lower bound as VarInt for each axis, then row-major elements with the last axis varying fastest. Dictionaries use a VarUInt entry count and successive keys and values. String keys use the string body without a presence marker. Object fields and properties follow ordinal member name order and write only their values. A compiler reorder therefore has no effect.

Converters opt into a self-describing subtree. Tags `00`, `01`, `02`, `03`, `05`, and `06` denote null, string, JSON number, boolean, array, and object. Strings and JSON numbers use the string body. A boolean is one byte. Arrays contain a VarUInt count and tagged values. Objects contain a VarUInt count followed by string keys and tagged values. Unknown tags and trailing payload are errors.

## Schema descriptor

The header fingerprints a deterministic type graph. On the first visit to a type it is assigned a zero-based ordinal. Repeated visits write `00` and the type ordinal as VarUInt. First visits emit the following kind byte and description.

| Kind | Description |
| ---: | --- |
| `01` | Scalar ID |
| `02` | Enum, followed by its underlying type description |
| `03` | Nullable, followed by its underlying type description |
| `04` | Array rank as VarUInt, one byte for vector (1) or non-vector (0), then element description |
| `05` | Sequence, followed by the element description |
| `06` | Dictionary, followed by key and element descriptions |
| `07` | Object, with a byte for value type (1) or reference type (0), then member count as VarUInt and ordinal-sorted member names and type descriptions |
| `08` | Converter wire identifier as a string |
| `09` | Untyped or interface declaration whose non-null values require registered subtypes |

When reference mode is enabled, a byte indicating whether that shape can be a reference definition is written immediately after every first-visit kind byte. After the kind description, a VarUInt subtype count and the ordinal-sorted pairs of discriminator string and subtype description are appended. The traversal starts at the root and recurses during each type description.

Schemas are structural. Renaming a CLR class or changing declaration order can be compatible when the descriptor stays identical. Changes to serialized member names, number of members, or wire shapes fail matching. Nominal type changes with the same descriptor are wire-compatible. This version has a single strict mode. Read older data with its retained model and explicitly migrate it when the wire contract changes.

## Hex fixture

For a reference type with `int A = -2` and `bool Z = true`, the raw body is `01 03 01`. The descriptor is `07 00 02 01 41 01 05 00 01 5a 01 11 00 00`. The version-one fixture has the following bytes.

```text
50 52 53 4d 01 00 27 f4 d4 3b 0f 3e 6a d4 25 3a
14 64 5e da 0a c5 03 00 00 00 1f 1f dd 26 a4 a6 a4
```

The last three bytes are the transformed body. The three preceding octet groups encode the schema, length, and checksum. The repository fixture verifies that models with the same ordinal contract serialize identically across all four frameworks.

Boolean masks, string tables, and several additional compression strategies are left for measured follow-up. Version 1 uses one-byte presence and boolean markers.
