# YAML

```csharp
string text = Prism.ToYaml(person);
var copy = Prism.FromYaml<Person>(text);
```

YamlDotNet provides event-based parsing and emission. A document contains one value. Mappings use string keys. Plain scalars recognize null, booleans, and JSON-style numbers. Other scalars, including date-looking or hexadecimal-looking tokens, are strings in the shared model. Output quotes string values to preserve the distinction. `WriteIndented = false` selects flow collections.

Prism rejects anchors, aliases, explicit tags, merge keys, duplicate keys and multiple documents. Typed subtype selection uses the same registered discriminator envelope as JSON.
