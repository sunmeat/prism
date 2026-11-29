# Options

Create `PrismOptions` with init-only properties, then reuse it across calls. Registration lists, naming policies, predicates, and converter objects should stay stable and support concurrent calls when reused.

| Setting | Default and effect |
| --- | --- |
| `WriteIndented` | True. Pretty JSON and XML and block YAML. Also controls indentation in the TOML writer. |
| `Compress` | False. Binary only. Keeps Brotli output when it is smaller. |
| `CompressionLevel` | Fastest. Controls Brotli effort. |
| `EncryptionKey` | Empty. Binary AES-GCM accepts 16, 24 and 32 bytes. |
| `OmitNullMembers` | False. Omits null-valued CLR object members from text and CBOR when enabled. |
| `MaxDepth` | 64. Range 1–128. Bounds parsing and CLR graph traversal. |
| `MaxBytes` | 64 MiB. Bounds input, expanded binary payload, and final output. |
| `MaxCollectionLength` | 1,000,000 entries per collection or object. |
| `MaxValues` | 2,000,000 values per traversal. |
| `RejectUnknownMembers` | False. Unknown text or CBOR object members are ignored. Enabling this rejects unknown names while still skipping explicitly excluded members. |
| `PropertyNameCaseInsensitive` | False. Case-insensitive model binding can be enabled for text and CBOR. |
| `PropertyNamingPolicy` | Null. Can rename CLR members, for example with `JsonNamingPolicy.CamelCase`. |
| `EnumsAsStrings` | False. When enabled, writes enum names in text and CBOR. Binary stays numeric. |
| `PreserveReferences` | False. Enable for reference identity and cycles in mutable binary contracts. Use the same mode for reading and writing. |
| `IncludeNonPublicMembers` | False. Opts into non-public fields, accessors, and matched constructors. |
| `ExcludeMember` | Null. An application predicate can remove members from the contract. |
| `DerivedTypes` | Empty allowlist. Registers stable polymorphic discriminators. |
| `Converters` | Empty. Registers trusted converters keyed by CLR type. |

Prism Binary v1 always checks the structural fingerprint. Default graph traversal rejects cycles. Text and CBOR serialize repeated references by value and reject cycles.
