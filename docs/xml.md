# XML

```csharp
string text = Prism.ToXml(person);
var copy = Prism.FromXml<Person>(text);
```

Prism reads and writes a fixed XML 1.0 vocabulary. Objects are `<object>` elements with `<member name="...">` children. Arrays are `<array>` with consecutive value children. Scalars are `<string>`, `<number>`, `<boolean>`, and `<null/>`. This layout accepts arbitrary valid XML attribute text in keys and supports conversion from JSON or YAML without needing tag names derived from CLR members.

```xml
<?xml version="1.0" encoding="utf-8"?>
<object>
  <member name="Age"><number>29</number></member>
  <member name="Name"><string>Олена</string></member>
</object>
```

XML 1.0 disallowed characters, such as U+0000, cause an error. Readers accept UTF-8 and reject DTDs, external entities and unknown vocabulary. Documents written by other XML serializers require an adapter if they use a different vocabulary.
