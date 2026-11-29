<p align="center"><img src="https://raw.githubusercontent.com/sunmeat/prism/main/docs/prism.png" width="96" alt="Sunmeat.Prism logo"></p>

# Sunmeat.Prism

**One object. Any format.**

Prism serializes ordinary C# objects as Prism Binary, JSON, XML, YAML, TOML, or CBOR through a single API.

[![NuGet](https://img.shields.io/nuget/vpre/Sunmeat.Prism?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Prism)
[![CI](https://github.com/sunmeat/prism/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/prism/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[Українська](README.uk.md)

## Install

The first planned NuGet version is `0.1.0-alpha.1`. Run the following command after publication.

```shell
dotnet add package Sunmeat.Prism --version 0.1.0-alpha.1
```

A single package includes all six codecs. It targets .NET **8, 9, 10, and 11**. See the runtime and platform verification details. [Compatibility](docs/compatibility.md)

## Quick start

```csharp
using Sunmeat.Prism;

var person = new Person { Name = "Олена 🌻", Age = 29, IsAdult = true, Password = "local-only" };

byte[] binary = Prism.Serialize(person);
Person restored = Prism.Deserialize<Person>(binary);

var jsonCopy = Prism.FromJson<Person>(Prism.ToJson(person));
var xmlCopy = Prism.FromXml<Person>(Prism.ToXml(person));
var yamlCopy = Prism.FromYaml<Person>(Prism.ToYaml(person));
var tomlCopy = Prism.FromToml<Person>(Prism.ToToml(person));
var cborCopy = Prism.FromCbor<Person>(Prism.ToCbor(person));

public sealed class Person
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public bool IsAdult;
    [NonSerialize] public string Password { get; set; } = "";
}
```

Prism includes public fields and restorable public properties by default. `[NonSerialize]` excludes a member in both directions for all formats. Positional records, parameterized constructors, init-only properties, and common immutable collections are supported. [Contract rules](docs/compatibility.md)

## Files, encryption, and conversion

```csharp
using System.Security.Cryptography;
using Sunmeat.Prism;

await Prism.SaveAsync(person, "person.yaml", cancellationToken: cancellationToken);
var restored = await Prism.LoadAsync<Person>("person.yaml", cancellationToken: cancellationToken);
Prism.Save(person, "person.data", PrismFormat.Cbor);

var options = new PrismOptions
{
    Compress = true,
    EncryptionKey = RandomNumberGenerator.GetBytes(32)
};
byte[] encrypted = Prism.Serialize(person, options);
var decrypted = Prism.Deserialize<Person>(encrypted, options);

string json = Prism.ToJson(person);
string yaml = Prism.ConvertText(json, PrismFormat.Json, PrismFormat.Yaml);
byte[] binary = Prism.Convert<Person>(json, PrismFormat.Json, PrismFormat.Binary);
```

The unencrypted binary payload uses a reversible byte transformation. Use AES-GCM for confidentiality and authentication, and manage the key separately from the document. [Security](docs/security.md)

## Formats and limitations

| Format | Main use |
| --- | --- |
| [Prism Binary](docs/binary-format.md) | Type-driven, compact payloads with strict schema matching, optional Brotli and AES-GCM |
| [JSON](docs/json.md) | UTF-8 JSON objects, arrays, and values |
| [XML](docs/xml.md) | Prism's XML value vocabulary |
| [YAML](docs/yaml.md) | Single-document YAML with string keys and a restricted scalar schema |
| [TOML](docs/toml.md) | TOML tables without null values or numeric precision loss on output |
| [CBOR](docs/cbor.md) | Definite-length CBOR with byte strings, big integers, and decimal fractions |

Prism Binary is an alpha protocol. Changes to serialized member names or wire shapes affect schema compatibility. Cycles require binary reference preservation and mutable contracts. Each codec has representation limits, and conversion follows the shared value model. Native AOT and trimming are unverified. [Options](docs/options.md) · [Compatibility](docs/compatibility.md)

## Architecture and contributions

Prism maps models through one cached contract system. Format codecs then handle the shared value representation. The binary codec uses the CLR schema to write positional values. Extensions can supply an application converter or a complete format codec. [Architecture](docs/architecture.md) · [Converters](docs/custom-converters.md)

Use the pinned SDK and install the four target runtimes. Run the following from the repository root before opening a pull request.

```shell
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release
dotnet test -c Release
dotnet pack -c Release -o artifacts
bash scripts/check-package.sh artifacts
```

Keep the binary fixture aligned with the protocol version and document wire changes. Benchmark inputs, measured timings, allocations and payload sizes are available in the benchmark guide. [Benchmarks](docs/benchmarks.md) · [Getting started](docs/getting-started.md) · [Publishing](docs/publishing.md) · [Публікація українською](docs/publishing.uk.md) · [MIT license](LICENSE)
