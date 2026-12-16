![Sunmeat.Prism logo](https://raw.githubusercontent.com/sunmeat/prism/main/docs/prism.png)

# Sunmeat.Prism

**One object. Any format.**

Prism serializes ordinary C# objects as Prism Binary, JSON, XML, YAML, TOML, or CBOR through a single API.

[![NuGet](https://img.shields.io/nuget/v/Sunmeat.Prism?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Prism)
[![CI](https://github.com/sunmeat/prism/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/prism/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/prism/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[Українська](https://github.com/sunmeat/prism/blob/main/README.uk.md)

## Install

Current release: **1.0.2**.

Install Sunmeat.Prism from NuGet:

```shell
dotnet add package Sunmeat.Prism --version 1.0.2
```

Or install the latest available version:

```shell
dotnet add package Sunmeat.Prism
```

A single package includes all six codecs. It targets .NET **8, 9, 10, and 11**.

See the runtime and platform verification details.

[Compatibility](https://github.com/sunmeat/prism/blob/main/docs/compatibility.md)

## Quick start

```csharp
using Sunmeat.Prism;

var person = new Person
{
    Name = "Олена 🌻",
    Age = 29,
    IsAdult = true,
    Password = "local-only"
};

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

    [NonSerialize]
    public string Password { get; set; } = "";
}
```

Prism includes public fields and restorable public properties by default.

`[NonSerialize]` excludes a member in both directions for all formats.

Positional records, parameterized constructors, init-only properties, and common immutable collections are supported.

[Contract rules](https://github.com/sunmeat/prism/blob/main/docs/compatibility.md)

## Files, encryption, and conversion

```csharp
using System.Security.Cryptography;
using Sunmeat.Prism;

await Prism.SaveAsync(
    person,
    "person.yaml",
    cancellationToken: cancellationToken);

var restored = await Prism.LoadAsync<Person>(
    "person.yaml",
    cancellationToken: cancellationToken);

Prism.Save(person, "person.data", PrismFormat.Cbor);

var options = new PrismOptions
{
    Compress = true,
    EncryptionKey = RandomNumberGenerator.GetBytes(32)
};

byte[] encrypted = Prism.Serialize(person, options);
var decrypted = Prism.Deserialize<Person>(encrypted, options);

string json = Prism.ToJson(person);

string yaml = Prism.ConvertText(
    json,
    PrismFormat.Json,
    PrismFormat.Yaml);

byte[] binary = Prism.Convert<Person>(
    json,
    PrismFormat.Json,
    PrismFormat.Binary);
```

The unencrypted binary payload uses a reversible byte transformation.

Use AES-GCM for confidentiality and authentication, and manage the key separately from the document.

[Security](https://github.com/sunmeat/prism/blob/main/docs/security.md)

## Formats and limitations

| Format | Main use |
| --- | --- |
| [Prism Binary](https://github.com/sunmeat/prism/blob/main/docs/binary-format.md) | Type-driven, compact payloads with strict schema matching, optional Brotli and AES-GCM |
| [JSON](https://github.com/sunmeat/prism/blob/main/docs/json.md) | UTF-8 JSON objects, arrays, and values |
| [XML](https://github.com/sunmeat/prism/blob/main/docs/xml.md) | Prism's XML value vocabulary |
| [YAML](https://github.com/sunmeat/prism/blob/main/docs/yaml.md) | Single-document YAML with string keys and a restricted scalar schema |
| [TOML](https://github.com/sunmeat/prism/blob/main/docs/toml.md) | TOML tables without null values or numeric precision loss on output |
| [CBOR](https://github.com/sunmeat/prism/blob/main/docs/cbor.md) | Definite-length CBOR with byte strings, big integers, and decimal fractions |

Prism Binary is an alpha protocol. Changes to serialized member names or wire shapes affect schema compatibility.

Cycles require binary reference preservation and mutable contracts.

Each codec has representation limits, and conversion follows the shared value model.

Native AOT and trimming are unverified.

[Options](https://github.com/sunmeat/prism/blob/main/docs/options.md) ·
[Compatibility](https://github.com/sunmeat/prism/blob/main/docs/compatibility.md)

## Architecture and contributions

Prism maps models through one cached contract system.

Format codecs then handle the shared value representation.

The binary codec uses the CLR schema to write positional values. Extensions can supply an application converter or a complete format codec.

[Architecture](https://github.com/sunmeat/prism/blob/main/docs/architecture.md) ·
[Converters](https://github.com/sunmeat/prism/blob/main/docs/custom-converters.md)

Use the pinned SDK and install the four target runtimes.

Run the following from the repository root before opening a pull request.

```shell
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release
dotnet test -c Release
dotnet pack -c Release -o artifacts
bash scripts/check-package.sh artifacts
```

Keep the binary fixture aligned with the protocol version and document wire changes.

Benchmark inputs, measured timings, allocations and payload sizes are available in the benchmark guide.

[Benchmarks](https://github.com/sunmeat/prism/blob/main/docs/benchmarks.md) ·
[Getting started](https://github.com/sunmeat/prism/blob/main/docs/getting-started.md) ·
[Publishing](https://github.com/sunmeat/prism/blob/main/docs/publishing.md) ·
[MIT license](https://github.com/sunmeat/prism/blob/main/LICENSE)

---

## Sunmeat ecosystem

Independent .NET libraries with a shared philosophy: simple APIs, modularity and open source.

| Library | Purpose | NuGet / Status |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) **(this project)** | Serialization and format conversion | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Structured logging | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP requests and API communication | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Code analysis and architecture visualization | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Validation and argument checks | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Data comparison and patches | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Object mapping and transformation | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Synthetic data and test fixtures | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Multichannel notifications | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Cryptography and secret storage | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | File systems, storage and backups | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Document generation and processing | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Scribe/1.0.0) |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | In-process Mediator, CQRS and Event Bus | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Flux/) |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Unified API for cloud and local AI models, routing and cost control | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Synapse/) |

[All published packages](https://www.nuget.org/profiles/sunmeat) · [Ecosystem website](https://sunmeat.dev/dotnet)

---

## ❤️ Support the project

Sunmeat.Prism is free, open-source software created and
maintained by an independent developer.

If Prism saves you time, simplifies your code, or becomes
a valuable part of your projects, consider supporting its
continued development.

Your support helps fund:

- New features and serialization formats.
- Performance improvements and optimizations.
- Documentation, examples, and automated tests.
- Long-term maintenance and compatibility.
- New open-source .NET libraries and developer tools.

Every contribution, regardless of its size, makes a difference.

[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Star on GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/prism)
[![Developer website](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

You can also support the project by starring the repository,
reporting issues, contributing code, or sharing Prism with
other developers.


---

**Built with curiosity. Shared with the community.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
