# Compatibility

The package includes `net8.0`, `net9.0`, `net10.0`, and `net11.0` assemblies. Tests and package-consumer checks ran on Linux x64 with runtimes 8.0.34, 9.0.23, 10.0.15, and 11.0.0. The GitHub Actions matrix runs the same target frameworks on Ubuntu, Windows and macOS. Framework compatibility and Microsoft's runtime lifecycle are tracked separately. The Linux .NET 8 coverage run measured 93.62% line coverage and 86.58% branch coverage for the library.

## Default CLR contracts

Public instance fields and restorable properties participate in serialization. Statics, constants, events, indexers, delegates, and compiler-generated backing fields are excluded. Getter-only properties and readonly fields participate when a selected constructor accepts their values; computed getters stay outside the contract. `[NonSerialize]`, `[NonSerialized]` on fields, and `ExcludeMember` remove members from both projection and binding. Derived overrides inherit `[NonSerialize]`.

Constructor matching uses CLR member names, case-insensitively, and exact parameter types. Selection prefers constructors that bind the most read-only members, then the most members overall, then the fewest parameters. Optional parameters use declared defaults when absent. A missing required value receives its CLR default. Implement validation in the model where absence needs to fail. Unbound writable members retain values set by their constructor until the document supplies a value.

Supported contracts include standard numerics, enums, date/time and identifier types, plain classes and structs, positional records, reference and value tuples, primitives, generic models, arrays with arbitrary rank or lower bounds, mutable lists, queues, stacks, sets and dictionaries, their common generic interfaces, and the common `System.Collections.Immutable` collection families. The default collection comparer is assumed. A comparer with different semantics requires a converter. Collection interfaces restore to supported implementations. Immutable collections and constructor-bound CLR objects are restored by value.

## Polymorphism and evolution

Register concrete runtime subtypes at every declared polymorphic location. Text and CBOR put the discriminator in `$type` and the subtype data in `$value`. With registrations, an instance of the concrete declared base type uses a `$value`-only envelope. An abstract declaration or `object` requires an explicitly allowed type for non-null values. Binary writes integer indices. These indices refer to the searched type's registration order after ordinal sorting by discriminator.

```csharp
var options = new PrismOptions
{
    DerivedTypes = [new(typeof(Animal), typeof(Dog), "dog")]
};
Animal animal = new Dog { Name = "Rex" };
var copy = Prism.FromJson<Animal>(Prism.ToJson(animal, options), options);
```

Strict binary compatibility is based on the structural fingerprint. For migrations, retain a CLR definition of the old shape and map the restored value to the new type. Some differences, such as members excluded from both contracts or declaration order, leave the fingerprint intact.

Native integer width depends on process architecture. Strict UTF-8 rejects invalid surrogate pairs in strings. Binary can preserve an isolated UTF-16 code unit in a `char`, while text and CBOR reject such a character. Native AOT and trimming require preservation of all reflected types and members and have not been verified. A source generator and standalone codec packages are future work.
