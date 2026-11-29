# Як зібрати й опублікувати Sunmeat.Prism на NuGet

Проєкт `Sunmeat.Prism` уже налаштовано як бібліотеку, з якої `dotnet pack` створює NuGet-пакет. Ідентифікатор `Sunmeat.Prism` і версію `0.1.0-alpha.1` задано властивостями `PackageId` і `Version`. [Файл проєкту](../src/Sunmeat.Prism/Sunmeat.Prism.csproj)

## 1. Зберіть пакет

Встановіть .NET 11 SDK відповідно до `global.json`. Для запуску всього набору тестів потрібні також середовища виконання .NET 8, 9 і 10. Із кореня репозиторію виконайте такі команди. [Версія SDK](../global.json)

```shell
dotnet --version
dotnet test -c Release
dotnet pack src/Sunmeat.Prism/Sunmeat.Prism.csproj -c Release -o artifacts
```

У каталозі `artifacts` з’являться два файли.

| Файл | Призначення |
| --- | --- |
| `Sunmeat.Prism.0.1.0-alpha.1.nupkg` | Бібліотека для .NET 8, 9, 10 та 11 |
| `Sunmeat.Prism.0.1.0-alpha.1.snupkg` | Символи налагодження |

Готові файли також доступні в артефакті **Sunmeat.Prism-packages** успішного прогону CI. [GitHub Actions](https://github.com/sunmeat/prism/actions/workflows/ci.yml)

## 2. Перевірте встановлення з локального пакета

Якщо у вас є Bash, запустіть перевірку з кореня репозиторію. Скрипт створить окремий консольний проєкт і перевірить усі шість форматів на чотирьох цільових версіях .NET. [Скрипт перевірки](../scripts/check-package.sh)

```shell
bash scripts/check-package.sh artifacts
```

Для швидкої перевірки на .NET 11 скористайтеся цими командами у звичайному терміналі або PowerShell. `artifacts` слугує локальним джерелом пакета, а NuGet.org постачає його залежності.

```shell
dotnet new console -o ../PrismSmoke -f net11.0 --no-restore
dotnet add ../PrismSmoke/PrismSmoke.csproj package Sunmeat.Prism --version 0.1.0-alpha.1 --no-restore
dotnet restore ../PrismSmoke/PrismSmoke.csproj --source ./artifacts --source https://api.nuget.org/v3/index.json
```

Замініть вміст `../PrismSmoke/Program.cs` цим прикладом.

```csharp
using Sunmeat.Prism;

byte[] data = Prism.Serialize("Привіт, NuGet!");
Console.WriteLine(Prism.Deserialize<string>(data));
```

```shell
dotnet run --project ../PrismSmoke/PrismSmoke.csproj --no-restore
```

У консолі з’явиться `Привіт, NuGet!`.

## 3. Опублікуйте пакет на NuGet.org

1. У своєму профілі NuGet.org відкрийте **Trusted Publishing** і створіть політику для GitHub. Укажіть власника `sunmeat`, репозиторій `prism`, ім’я файлу `publish.yml` і середовище `nuget`. Для першого випуску дайте політиці право публікувати нові пакети й обмежте її ідентифікатором `Sunmeat.Prism`.
2. У репозиторії GitHub у **Settings → Environments** створіть середовище `nuget`. У **Settings → Secrets and variables → Actions → Variables** додайте `NUGET_USER` з іменем користувача профілю NuGet.org.
3. У GitHub відкрийте **Actions → Publish NuGet → Run workflow**, виберіть гілку `main` і введіть `Sunmeat.Prism` у поле підтвердження. Workflow повторно збере та перевірить пакет, отримає короткостроковий ключ через OIDC і надішле пакет та символи на NuGet.org.
4. Дочекайтеся появи версії на сторінці пакета й перевірте, що вона встановлюється в новий проєкт командою нижче.

[Налаштування Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) · [Workflow Publish NuGet](../.github/workflows/publish.yml) · [Сторінка пакета](https://www.nuget.org/packages/Sunmeat.Prism)

```shell
dotnet add package Sunmeat.Prism --version 0.1.0-alpha.1
```

Для наступного випуску змініть `Version` у файлі проєкту. Наприклад, для наступної альфа-версії використайте `0.1.0-alpha.2`. NuGet.org приймає кожну пару ідентифікатора та версії один раз. [Файл проєкту](../src/Sunmeat.Prism/Sunmeat.Prism.csproj)
