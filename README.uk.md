<p align="center"><img src="docs/prism.png" width="96" alt="Логотип Sunmeat.Prism"></p>

# Sunmeat.Prism

**Один об’єкт. Будь-який формат.**

Prism серіалізує звичайні об’єкти C# у Prism Binary, JSON, XML, YAML, TOML і CBOR через єдиний API.

[![NuGet](https://img.shields.io/nuget/vpre/Sunmeat.Prism?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Prism)
[![CI](https://github.com/sunmeat/prism/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/prism/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[English](README.md)

## Встановлення

Перша запланована версія на NuGet — `0.1.0-alpha.1`. Запустіть цю команду після публікації.

```shell
dotnet add package Sunmeat.Prism --version 0.1.0-alpha.1
```

Один пакет містить усі шість кодеків і підтримує .NET **8, 9, 10 і 11**. Пакет також можна зібрати з вихідного коду й установити локально. [Сумісність](docs/compatibility.md) · [Збирання та публікація пакета](docs/publishing.uk.md)

## Швидкий старт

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

За замовчуванням Prism включає публічні поля та публічні властивості, які можна відновити під час десеріалізації. Атрибут `[NonSerialize]` виключає член моделі із серіалізації та десеріалізації в усіх форматах. Підтримуються позиційні записи (`record`), конструктори з параметрами, властивості з `init` і поширені незмінні колекції. [Правила контрактів](docs/compatibility.md)

## Файли, шифрування та перетворення форматів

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

Для незашифрованих бінарних даних Prism застосовує оборотне перетворення байтів. Для конфіденційності й перевірки автентичності використовуйте AES-GCM і зберігайте ключ окремо від документа. [Безпека](docs/security.md)

## Формати й обмеження

| Формат | Призначення |
| --- | --- |
| [Prism Binary](docs/binary-format.md) | Компактні дані зі строгою перевіркою схеми типів і підтримкою Brotli та AES-GCM |
| [JSON](docs/json.md) | Об’єкти, масиви та значення JSON у кодуванні UTF-8 |
| [XML](docs/xml.md) | XML-словник елементів Prism для представлення значень |
| [YAML](docs/yaml.md) | Один документ з рядковими ключами й обмеженою схемою скалярних значень |
| [TOML](docs/toml.md) | Таблиці TOML без `null`, зі збереженням точності чисел під час запису |
| [CBOR](docs/cbor.md) | CBOR із визначеними довжинами, послідовностями байтів, великими цілими числами й десятковими дробами |

Prism Binary — протокол альфа-версії. Зміни імен серіалізованих членів або їхнього представлення впливають на сумісність схеми. Для циклічних посилань потрібні змінювані типи та ввімкнене збереження посилань у Prism Binary. Кожен кодек має власні обмеження представлення. Перетворення між форматами спирається на спільну модель значень. Сумісність із Native AOT і trimming ще не перевірено. [Налаштування](docs/options.md) · [Сумісність](docs/compatibility.md)

## Архітектура й внески

Prism зіставляє моделі зі спільним набором контрактів, які кешуються. Кодеки працюють зі спільним представленням значень. Бінарний кодек використовує схему CLR, щоб записувати значення членів за позицією. Для розширення бібліотеки можна додати власний конвертер типу або кодек формату. [Архітектура](docs/architecture.md) · [Конвертери](docs/custom-converters.md)

Використовуйте версію SDK із `global.json` і встановіть середовища виконання для всіх чотирьох цільових версій .NET. Перед відкриттям pull request виконайте ці команди з кореня репозиторію.

```shell
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build -c Release
dotnet test -c Release
dotnet pack -c Release -o artifacts
bash scripts/check-package.sh artifacts
```

Підтримуйте відповідність тестового бінарного зразка версії протоколу й документуйте зміни формату. Посібник із бенчмарків містить вхідні дані, виміряний час виконання, обсяг виділеної пам’яті й розміри результатів. [Бенчмарки](docs/benchmarks.md) · [Початок роботи](docs/getting-started.md) · [Публікація NuGet](docs/publishing.uk.md) · [Ліцензія MIT](LICENSE)
