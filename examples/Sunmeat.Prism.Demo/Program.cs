using System.Security.Cryptography;
using Sunmeat.Prism;

var person = new Person { Name = "Олена 🌻", Age = 29, IsAdult = true, Password = "hidden" };
var binary = Prism.Serialize(person);
Console.WriteLine(Prism.Deserialize<Person>(binary).Name);

foreach (var format in new[] { PrismFormat.Json, PrismFormat.Xml, PrismFormat.Yaml, PrismFormat.Toml })
{
    var text = Prism.SerializeText(person, format);
    Console.WriteLine(text);
    Console.WriteLine(Prism.Deserialize<Person>(text, format).Age);
}

Console.WriteLine(Prism.FromCbor<Person>(Prism.ToCbor(person)).IsAdult);
var key = RandomNumberGenerator.GetBytes(32);
var options = new PrismOptions { EncryptionKey = key, Compress = true };
Console.WriteLine(Prism.Deserialize<Person>(Prism.Serialize(person, options), options).Name);

public sealed class Person
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public bool IsAdult;
    [NonSerialize] public string Password { get; set; } = "";
}
