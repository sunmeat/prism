<p align="center"><img src="docs/prism.png" width="96" alt="Логотип Sunmeat.Prism"></p>

# Sunmeat.Prism

**One object. Any format.**

Sunmeat.Prism серіалізує звичайні об’єкти C# у Prism Binary, JSON, XML, YAML, TOML і CBOR через єдиний API.

[![NuGet](https://img.shields.io/nuget/vpre/Sunmeat.Prism?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Prism)
[![CI](https://github.com/sunmeat/prism/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/prism/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[English](README.md)

## Встановлення

Перша запланована версія на NuGet — `0.1.0-alpha.1`. Запустіть цю команду після публікації.

```shell
dotnet add package Sunmeat.Prism --version 0.1.0-alpha.1
```

Один пакет містить усі шість форматів і націлений на .NET 8, 9, 10 і 11. [Сумісність](docs/compatibility.md)

## Швидкий старт

```csharp
using Sunmeat.Prism;

var contact = new Contact { Name = "Олена 🌻", Age = 29, Token = "local-only" };
var restored = Prism.Deserialize<Contact>(Prism.Serialize(contact));
var json = Prism.FromJson<Contact>(Prism.ToJson(contact));
var xml = Prism.FromXml<Contact>(Prism.ToXml(contact));
var yaml = Prism.FromYaml<Contact>(Prism.ToYaml(contact));
var toml = Prism.FromToml<Contact>(Prism.ToToml(contact));
var cbor = Prism.FromCbor<Contact>(Prism.ToCbor(contact));

public sealed class Contact
{
    public string Name { get; set; } = "";
    public int Age;
    [NonSerialize] public string Token { get; set; } = "";
}
```

За замовчуванням до контракту входять публічні поля й властивості, які можна відновити. `[NonSerialize]` виключає член моделі в обох напрямках.

## Файли, шифрування і конвертація

```csharp
using System.Security.Cryptography;
using Sunmeat.Prism;

await Prism.SaveAsync(contact, "contact.yaml", cancellationToken: cancellationToken);
var loaded = await Prism.LoadAsync<Contact>("contact.yaml", cancellationToken: cancellationToken);
Prism.Save(contact, "contact.data", PrismFormat.Cbor);

var options = new PrismOptions { Compress = true, EncryptionKey = RandomNumberGenerator.GetBytes(32) };
var encrypted = Prism.Serialize(contact, options);
var decrypted = Prism.Deserialize<Contact>(encrypted, options);

var xmlText = Prism.ConvertText(Prism.ToJson(contact), PrismFormat.Json, PrismFormat.Xml);
var binary = Prism.Convert<Contact>(xmlText, PrismFormat.Xml, PrismFormat.Binary);
```

Prism Binary перевіряє схему CLR, підтримує Brotli й автентифіковане шифрування AES-GCM. Для конфіденційності використовуйте шифрування та зберігайте ключ окремо. TOML вимагає таблицю верхнього рівня, відхиляє `null` і значення, які неможливо записати зі збереженням точності. XML використовує словник елементів Prism. Цикли підтримуються лише в Prism Binary з увімкненим збереженням посилань і придатними до зміни типами. [Специфікація](docs/binary-format.md) · [Безпека](docs/security.md) · [Обмеження](docs/compatibility.md)

## Розробка

Кодеки використовують спільні кешовані контракти. Нові формати можна додавати через `IPrismFormatCodec`, а спеціальні представлення типів — через `IPrismConverter`. Для внесення змін запустіть команди з англомовного README. Результати вимірювання часу, пам’яті та розміру наведено в документації. [Архітектура](docs/architecture.md) · [Вимірювання](docs/benchmarks.md) · [Публікація](docs/publishing.md) · [Ліцензія MIT](LICENSE)
