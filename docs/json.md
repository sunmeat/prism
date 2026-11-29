# JSON

```csharp
string text = Prism.ToJson(person);
var copy = Prism.FromJson<Person>(text);
```

Prism uses the .NET JSON reader and writer over the shared model. Instances and dictionaries with string keys become objects. Other dictionaries become lists of `[key,value]` pairs. Byte arrays become base64 strings. Integral and decimal values use JSON numeric tokens, including integers wider than 64 bits. Consumers that use IEEE double for every JSON number can round these values. Date and time values use invariant strings, and NaN and infinities use string spellings.

Property names are case-sensitive by default. `PropertyNamingPolicy`, `PropertyNameCaseInsensitive`, `WriteIndented`, `EnumsAsStrings`, and `RejectUnknownMembers` are configurable. Duplicate keys, trailing values, and malformed JSON fail.
