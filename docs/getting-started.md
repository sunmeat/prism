# Getting started

Add `Sunmeat.Prism` to a .NET 8, 9, 10, or 11 project. The package includes every built-in codec.

```csharp
using Sunmeat.Prism;

var original = new Entry { Title = "Щоденник", Index = 8 };
byte[] payload = Prism.Serialize(original);
Entry restored = Prism.Deserialize<Entry>(payload);

string json = Prism.SerializeText(original, PrismFormat.Json);
Entry fromJson = Prism.Deserialize<Entry>(json, PrismFormat.Json);

public sealed class Entry
{
    public string Title { get; set; } = "";
    public int Index;
}
```

`Serialize` returns bytes for every format. The text formats return UTF-8 bytes through this overload and strings through `SerializeText`, `ToJson`, `ToXml`, `ToYaml`, and `ToToml`. Deserialization accepts byte arrays, spans, memory, streams, and text where applicable.

```csharp
using System.Buffers;
using Sunmeat.Prism;

var writer = new ArrayBufferWriter<byte>();
Prism.Serialize(original, writer);
var fromBuffer = Prism.Deserialize<Entry>(writer.WrittenMemory);

Prism.Save(original, "entry.xml");
var fromFile = await Prism.LoadAsync<Entry>("entry.xml", cancellationToken: cancellationToken);

using var stream = new MemoryStream();
await Prism.SerializeAsync(original, stream, PrismFormat.Json, cancellationToken: cancellationToken);
stream.Position = 0;
var fromStream = await Prism.DeserializeAsync<Entry>(stream, PrismFormat.Json, cancellationToken: cancellationToken);
```

Stream operations handle one document and leave the stream open. Readers consume from the current position to EOF. File suffixes are case-insensitive and include `.prism`, `.json`, `.xml`, `.yaml`, `.yml`, `.toml`, and `.cbor`. An explicit format overrides the suffix. Save operations write a temporary file in the destination directory and replace the destination when the write completes. Async methods use async I/O and observe cancellation at I/O boundaries. Model mapping and encoding are synchronous.

Enable extension methods with `using Sunmeat.Prism.Extensions;` to use `original.ToPrism()`, `payload.FromPrism<Entry>()`, `original.ToJson()`, and `original.ToYaml()`. The example project exercises the six formats and authenticated encryption.

## Conversion

`ConvertText` translates between JSON, XML, YAML and TOML with the shared document model. `Convert(ReadOnlySpan<byte>, ...)` also supports CBOR. Use `Convert<T>` when either side is Prism Binary or when CLR model validation and exclusions must run during conversion. Source and destination options may be specified independently. CBOR byte strings become base64 strings in textual output. TOML rejects inputs that its value model cannot represent.

```csharp
string yaml = Prism.ConvertText(json, PrismFormat.Json, PrismFormat.Yaml);
byte[] binary = Prism.Convert<Entry>(yaml, PrismFormat.Yaml, PrismFormat.Binary);
byte[] cbor = Prism.Convert<Entry>(binary, PrismFormat.Binary, PrismFormat.Cbor);
```
