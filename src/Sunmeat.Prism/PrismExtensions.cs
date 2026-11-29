namespace Sunmeat.Prism.Extensions;

/// <summary>Opt-in extension methods for common Prism operations.</summary>
public static class PrismExtensions
{
    /// <summary>Serializes a value as Prism Binary.</summary>
    public static byte[] ToPrism<T>(this T value, PrismOptions? options = null) => Prism.Serialize(value, options);
    /// <summary>Deserializes Prism Binary into a declared type.</summary>
    public static T FromPrism<T>(this byte[] data, PrismOptions? options = null) => Prism.Deserialize<T>(data, options);
    /// <summary>Serializes a value as JSON.</summary>
    public static string ToJson<T>(this T value, PrismOptions? options = null) => Prism.ToJson(value, options);
    /// <summary>Serializes a value as YAML.</summary>
    public static string ToYaml<T>(this T value, PrismOptions? options = null) => Prism.ToYaml(value, options);
}
