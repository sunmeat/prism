#!/usr/bin/env bash
set -euo pipefail

feed="$(cd "${1:?Supply a directory containing a Sunmeat.Prism NuGet package}" && pwd)"
shopt -s nullglob
packages=("$feed"/Sunmeat.Prism.*.nupkg)
if [[ ${#packages[@]} -ne 1 ]]; then
  echo "Expected exactly one Sunmeat.Prism .nupkg." >&2
  exit 1
fi
version="${packages[0]##*/Sunmeat.Prism.}"
version="${version%.nupkg}"
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
export NUGET_PACKAGES="$scratch/packages"

cat > "$scratch/NuGet.Config" <<CONFIG
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Sunmeat.Prism" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
CONFIG
cat > "$scratch/Consumer.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net8.0;net9.0;net10.0;net11.0</TargetFrameworks>
    <CheckEolTargetFramework>false</CheckEolTargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="Sunmeat.Prism" Version="[$version]" /></ItemGroup>
</Project>
PROJECT
cat > "$scratch/Program.cs" <<'PROGRAM'
using Sunmeat.Prism;

foreach (var format in Enum.GetValues<PrismFormat>())
{
    var input = new Person { Name = "Олена 🌻", Age = 42, Password = "ignored" };
    var actual = Prism.Deserialize<Person>(Prism.Serialize(input, format), format);
    if (actual.Name != input.Name || actual.Age != input.Age || actual.Password.Length != 0)
        throw new InvalidOperationException($"Packaged {format} codec failed.");
}
Console.WriteLine($"All six formats passed on {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}.");

public class Person
{
    public string Name { get; set; } = "";
    public int Age;
    [NonSerialize] public string Password { get; set; } = "";
}
PROGRAM

dotnet restore "$scratch/Consumer.csproj" --configfile "$scratch/NuGet.Config"
dotnet build "$scratch/Consumer.csproj" -c Release --no-restore
for framework in net8.0 net9.0 net10.0 net11.0; do
  dotnet run --project "$scratch/Consumer.csproj" -c Release --no-build --framework "$framework"
done
