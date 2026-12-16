![Логотип Sunmeat.Prism](https://raw.githubusercontent.com/sunmeat/prism/main/docs/prism.png)

# Sunmeat.Prism

**Один об’єкт. Будь-який формат.**

Prism серіалізує звичайні об’єкти C# у Prism Binary, JSON, XML, YAML, TOML і CBOR через єдиний API.

[![NuGet](https://img.shields.io/nuget/v/Sunmeat.Prism?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Prism)
[![CI](https://github.com/sunmeat/prism/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/prism/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/prism/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[English](https://github.com/sunmeat/prism/blob/main/README.md)

## Встановлення

Поточна опублікована версія на NuGet — `1.0.2`. Встановіть її за допомогою .NET CLI.

```shell
dotnet add package Sunmeat.Prism --version 1.0.2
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

---

## Екосистема Sunmeat

Незалежні бібліотеки .NET зі спільною філософією: простий API, модульність і відкритий код.

| Бібліотека | Призначення | NuGet / Статус |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) **(цей проєкт)** | Серіалізація та перетворення форматів | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Структуроване логування | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP-запити та взаємодія з API | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Аналіз коду та візуалізація архітектури | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Валідація та перевірка аргументів | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Порівняння даних і патчі | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Зіставлення та перетворення об’єктів | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Синтетичні та тестові дані | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Багатоканальні сповіщення | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Криптографія та зберігання секретів | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | Файлові системи, сховища та резервні копії | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Створення та обробка документів | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Scribe/1.0.0) |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) | Внутрішньопроцесний Mediator, CQRS та Event Bus | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Flux/) |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Єдиний API для хмарних і локальних ШІ-моделей, маршрутизація та контроль витрат | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Synapse/) |

[Усі опубліковані пакети](https://www.nuget.org/profiles/sunmeat) · [Сайт екосистеми](https://sunmeat.dev/dotnet)

---

## ❤️ Підтримайте проєкт

Добровільна підтримка допомагає розвивати бібліотеку, документацію та тести.

[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Зірка на GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/prism)
[![Сайт розробника](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

---

**Створено з допитливістю. Відкрито для спільноти.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)
