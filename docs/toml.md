# TOML

```csharp
string text = Prism.ToToml(person);
var copy = Prism.FromToml<Person>(text);
```

Tomlyn provides a TOML 1.1 reader and writer. The root must be a table. Prism rejects duplicate definitions. TOML has no null. By default Prism throws for nulls in tables and arrays. `OmitNullMembers` can intentionally omit null-valued CLR object members, but cannot drop dictionary entries or array elements.

TOML integers are limited to signed 64 bits. Fractional and exponent-form numbers must retain the same numeric value in the shortest round-trip representation of a finite IEEE double. Prism rejects values that fail this check when writing. Native dates and times are read as invariant strings in the shared model. Prism writes CLR dates and times as quoted strings and byte arrays as base64 strings. To round-trip models outside this subset, use a different format or opt into an application converter.
