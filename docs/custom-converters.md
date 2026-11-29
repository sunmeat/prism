# Custom converters and codecs

Implement `IPrismConverter` for an application type with custom semantics. It gets the CLR value and returns a non-null JSON element for a non-null value. Its stable `WireId` participates in the strict binary schema. Change that identifier when old payloads cannot be read by the new converter. Prism rejects converters that directly override a model with explicitly excluded members.

```csharp
using System.Text.Json;
using Sunmeat.Prism;

var options = new PrismOptions { Converters = [new KeyConverter()] };
var bytes = Prism.Serialize(new ProductKey("BX-13"), options);
var restored = Prism.Deserialize<ProductKey>(bytes, options);

public readonly record struct ProductKey(string Value);

public sealed class KeyConverter : IPrismConverter
{
    public Type TargetType => typeof(ProductKey);
    public string WireId => "product-key/1";
    public JsonElement Write(object value) =>
        JsonSerializer.SerializeToElement(((ProductKey)value).Value);
    public object Read(JsonElement value) =>
        new ProductKey(value.GetString() ?? throw new FormatException());
}
```

A converter is trusted application code. Keep excluded values out of any nested objects it projects. It must validate its input, be safe under concurrent calls where reused, and avoid putting secrets in error messages. Scalars and collection sizes still need to fit the selected format. Converter-managed values are represented by value in binary reference mode.

To add a complete encoding, implement `IPrismFormatCodec` and pass it to `Prism.SerializeWith` and `Prism.DeserializeWith`. The codec receives a projected `JsonElement`, so the ordinary CLR member contract and exclusions have already run on write. Return independently owned elements on read, for example by cloning the root of a temporary `JsonDocument`. An external codec must establish its own parser limits and avoid arbitrary CLR activation.
