using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace Sunmeat.Prism;

/// <summary>Identifies a built-in document format.</summary>
public enum PrismFormat
{
    /// <summary>Prism Binary.</summary>
    Binary,
    /// <summary>JSON text.</summary>
    Json,
    /// <summary>Prism XML value documents.</summary>
    Xml,
    /// <summary>YAML text.</summary>
    Yaml,
    /// <summary>TOML tables.</summary>
    Toml,
    /// <summary>Concise Binary Object Representation.</summary>
    Cbor
}

/// <summary>Excludes a field or property from Prism contracts in both directions.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class NonSerializeAttribute : Attribute;

/// <summary>Registers a wire discriminator for an explicitly allowed concrete subtype.</summary>
/// <param name="BaseType">Declared base type.</param>
/// <param name="DerivedType">Concrete subtype.</param>
/// <param name="Discriminator">Stable wire identifier.</param>
public sealed record PrismDerivedType(Type BaseType, Type DerivedType, string Discriminator);

/// <summary>Controls Prism operations. Collections and policies should remain stable after first use.</summary>
public sealed class PrismOptions
{
    /// <summary>Writes indented text where the format offers a choice.</summary>
    public bool WriteIndented { get; init; } = true;
    /// <summary>Attempts Brotli compression for Prism Binary and keeps it when smaller.</summary>
    public bool Compress { get; init; }
    /// <summary>Compression effort for Prism Binary.</summary>
    public CompressionLevel CompressionLevel { get; init; } = CompressionLevel.Fastest;
    /// <summary>A 16-, 24- or 32-byte AES-GCM key for Prism Binary.</summary>
    public ReadOnlyMemory<byte> EncryptionKey { get; init; }
    /// <summary>Omits null-valued object members in text and CBOR.</summary>
    public bool OmitNullMembers { get; init; }
    /// <summary>Maximum logical nesting depth, from 1 through 128.</summary>
    public int MaxDepth { get; init; } = 64;
    /// <summary>Maximum input, output and expanded binary payload size, in bytes.</summary>
    public int MaxBytes { get; init; } = 64 * 1024 * 1024;
    /// <summary>Maximum number of entries in any one collection or object.</summary>
    public int MaxCollectionLength { get; init; } = 1_000_000;
    /// <summary>Maximum total number of values in a document.</summary>
    public int MaxValues { get; init; } = 2_000_000;
    /// <summary>Rejects unknown members in text and CBOR. Excluded members always stay excluded.</summary>
    public bool RejectUnknownMembers { get; init; }
    /// <summary>Accepts case-insensitive object member names in text and CBOR.</summary>
    public bool PropertyNameCaseInsensitive { get; init; }
    /// <summary>Transforms serialized object member names.</summary>
    public JsonNamingPolicy? PropertyNamingPolicy { get; init; }
    /// <summary>Writes enum names in text and CBOR. Prism Binary uses the underlying integer.</summary>
    public bool EnumsAsStrings { get; init; }
    /// <summary>Preserves identity and cycles of supported mutable objects and collections in Prism Binary.</summary>
    public bool PreserveReferences { get; init; }
    /// <summary>Also considers non-public fields and accessors. Compiler-generated fields remain excluded.</summary>
    public bool IncludeNonPublicMembers { get; init; }
    /// <summary>Excludes additional members from the contract when the predicate returns true.</summary>
    public Func<Type, MemberInfo, bool>? ExcludeMember { get; init; }
    /// <summary>Allowlist for polymorphic contracts.</summary>
    public IReadOnlyList<PrismDerivedType> DerivedTypes { get; init; } = [];
    /// <summary>Converters keyed by their exact target type.</summary>
    public IReadOnlyList<IPrismConverter> Converters { get; init; } = [];
}

/// <summary>Defines trusted application-level conversion to and from the shared value model.</summary>
public interface IPrismConverter
{
    /// <summary>Exact type handled by the converter.</summary>
    Type TargetType { get; }
    /// <summary>Stable identifier. Change it when the converter changes wire compatibility.</summary>
    string WireId { get; }
    /// <summary>Projects an application value.</summary>
    JsonElement Write(object value);
    /// <summary>Constructs a value of <see cref="TargetType"/>.</summary>
    object Read(JsonElement value);
}

/// <summary>Adds an external document encoding over the shared JSON-compatible value model.</summary>
public interface IPrismFormatCodec
{
    /// <summary>Encodes a value as bytes.</summary>
    byte[] Encode(JsonElement value, PrismOptions options);
    /// <summary>Decodes bytes to a value.</summary>
    JsonElement Decode(ReadOnlySpan<byte> data, PrismOptions options);
}

/// <summary>Base exception for Prism operations.</summary>
public class PrismException : Exception
{
    /// <summary>Creates an exception with a safe diagnostic message.</summary>
    public PrismException(string message) : base(message) { }
}

/// <summary>Reports an unsupported model or unavailable object contract.</summary>
public sealed class PrismContractException(string message) : PrismException(message);

/// <summary>Reports malformed or incompatible data.</summary>
public sealed class PrismDataException(string message) : PrismException(message);

/// <summary>Reports a configured resource limit being exceeded.</summary>
public sealed class PrismLimitException(string message) : PrismException(message);

/// <summary>Reports missing keys or failed authentication.</summary>
public sealed class PrismAuthenticationException(string message) : PrismException(message);
