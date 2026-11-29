# Architecture

The `Sunmeat.Prism` assembly contains the facade and each built-in codec. One package avoids version coordination across coupled codecs while keeping format logic in separate source files.

- `Prism` owns format selection, public overloads, file and stream I/O, and error normalization.
- `Contracts` builds and caches reflection metadata, compiled public accessors when available, constructor mappings and allowlists. A weak cache ties options-specific metadata to the lifetime of the options.
- `ObjectMapper` applies contracts in both directions. Excluded data is left out before values reach a codec. It tracks active references and optionally serializes reference definitions for binary.
- `Values` holds shared scalars, maps, sequences and positional binary values and enforces budgets. `BinaryCodec` uses exact CLR scalar values and a deterministic wire schema.
- `TextCodecs` and `CborCodec` adapt the normalized representation to standard parsers. Trusted converters and external codecs extend the library through public interfaces.

The package buffers one document per operation. Streams make I/O asynchronous without scheduling the synchronous codec work on another thread. Reflection metadata is shared, while readers, writers and traversal state are per call. For future optimization, the binary codec and contract layer can gain direct typed entry points or source-generated accessors without changing the external facade.
