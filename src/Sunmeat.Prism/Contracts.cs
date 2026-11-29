using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Sunmeat.Prism;

internal enum ShapeKind : byte { Scalar = 1, Enum, Nullable, Array, Sequence, Dictionary, Object, Converter, Untyped }
internal enum Primitive : byte
{
    SByte = 1, Byte, Int16, UInt16, Int32, UInt32, Int64, UInt64, Int128, UInt128, NInt, NUInt,
    Half, Single, Double, Decimal, Boolean, Char, String, Guid, DateTime, DateTimeOffset,
    DateOnly, TimeOnly, TimeSpan, BigInteger, Uri, Bytes
}

internal sealed record Slot(string Name, MemberInfo Member, Type Type, bool Writable)
{
    private readonly Func<object, object?>? getter = MakeGetter(Member);
    private readonly Action<object, object?>? setter = Writable ? MakeSetter(Member, Type) : null;

    public object? Get(object source) => getter is { } access ? access(source) :
        Member is FieldInfo field ? field.GetValue(source) : ((PropertyInfo)Member).GetValue(source);

    public void Set(object source, object? value)
    {
        if (setter is { } access)
            access(source, value);
        else if (Member is FieldInfo field)
            field.SetValue(source, value);
        else
            ((PropertyInfo)Member).SetValue(source, value);
    }

    private static Func<object, object?>? MakeGetter(MemberInfo member)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported || !member.DeclaringType!.IsVisible ||
            (member is FieldInfo field ? !field.IsPublic : ((PropertyInfo)member).GetMethod?.IsPublic != true))
            return null;
        var source = Expression.Parameter(typeof(object));
        var receiver = Expression.Convert(source, member.DeclaringType);
        var access = Expression.MakeMemberAccess(receiver, member);
        return Expression.Lambda<Func<object, object?>>(Expression.Convert(access, typeof(object)), source).Compile();
    }

    private static Action<object, object?>? MakeSetter(MemberInfo member, Type type)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported || !member.DeclaringType!.IsVisible || member.DeclaringType.IsValueType ||
            (member is FieldInfo field ? !field.IsPublic : ((PropertyInfo)member).SetMethod?.IsPublic != true))
            return null;
        var source = Expression.Parameter(typeof(object));
        var value = Expression.Parameter(typeof(object));
        var receiver = Expression.Convert(source, member.DeclaringType);
        var access = Expression.MakeMemberAccess(receiver, member);
        return Expression.Lambda<Action<object, object?>>(Expression.Assign(access, Expression.Convert(value, type)), source, value).Compile();
    }
}

internal sealed class Shape(Type type, ShapeKind kind)
{
    public Type Type { get; } = type;
    public ShapeKind Kind { get; } = kind;
    public Primitive Primitive { get; init; }
    public Type? Element { get; init; }
    public Type? Key { get; init; }
    public Slot[] Slots { get; init; } = [];
    public HashSet<string> SlotNames { get; init; } = new(StringComparer.Ordinal);
    public HashSet<string> Excluded { get; init; } = new(StringComparer.Ordinal);
    public ConstructorInfo? Constructor { get; init; }
    public ParameterInfo[] ConstructorParameters { get; init; } = [];
    public Func<object>? CreateDefault { get; init; }
    public int[] Parameters { get; init; } = [];
    public IPrismConverter? Converter { get; init; }
    public Type? CollectionType { get; init; }
    public bool IsImmutable { get; init; }

    public bool Trackable => !Type.IsValueType && !IsImmutable && Kind switch
    {
        ShapeKind.Object => !Type.IsAbstract && Constructor is not null && ConstructorParameters.Length == 0,
        ShapeKind.Array or ShapeKind.Sequence or ShapeKind.Dictionary => true,
        ShapeKind.Scalar => Primitive == Primitive.Bytes,
        _ => false
    };
}

internal sealed class Contracts
{
    private static readonly ConditionalWeakTable<PrismOptions, Contracts> Cache = new();
    internal static readonly PrismOptions Defaults = new();
    private readonly ConcurrentDictionary<Type, Shape> shapes = new();
    private readonly Dictionary<Type, IPrismConverter> converters;
    private readonly Dictionary<Type, PrismDerivedType[]> derived;

    private static readonly Dictionary<Type, Primitive> Primitives = new()
    {
        [typeof(sbyte)] = Primitive.SByte,
        [typeof(byte)] = Primitive.Byte,
        [typeof(short)] = Primitive.Int16,
        [typeof(ushort)] = Primitive.UInt16,
        [typeof(int)] = Primitive.Int32,
        [typeof(uint)] = Primitive.UInt32,
        [typeof(long)] = Primitive.Int64,
        [typeof(ulong)] = Primitive.UInt64,
        [typeof(Int128)] = Primitive.Int128,
        [typeof(UInt128)] = Primitive.UInt128,
        [typeof(nint)] = Primitive.NInt,
        [typeof(nuint)] = Primitive.NUInt,
        [typeof(Half)] = Primitive.Half,
        [typeof(float)] = Primitive.Single,
        [typeof(double)] = Primitive.Double,
        [typeof(decimal)] = Primitive.Decimal,
        [typeof(bool)] = Primitive.Boolean,
        [typeof(char)] = Primitive.Char,
        [typeof(string)] = Primitive.String,
        [typeof(Guid)] = Primitive.Guid,
        [typeof(DateTime)] = Primitive.DateTime,
        [typeof(DateTimeOffset)] = Primitive.DateTimeOffset,
        [typeof(DateOnly)] = Primitive.DateOnly,
        [typeof(TimeOnly)] = Primitive.TimeOnly,
        [typeof(TimeSpan)] = Primitive.TimeSpan,
        [typeof(BigInteger)] = Primitive.BigInteger,
        [typeof(Uri)] = Primitive.Uri,
        [typeof(byte[])] = Primitive.Bytes
    };

    private static readonly Dictionary<Type, Type> Collections = new()
    {
        [typeof(IEnumerable<>)] = typeof(List<>),
        [typeof(ICollection<>)] = typeof(List<>),
        [typeof(IList<>)] = typeof(List<>),
        [typeof(IReadOnlyCollection<>)] = typeof(List<>),
        [typeof(IReadOnlyList<>)] = typeof(List<>),
        [typeof(ISet<>)] = typeof(HashSet<>),
        [typeof(IReadOnlySet<>)] = typeof(HashSet<>),
        [typeof(List<>)] = typeof(List<>),
        [typeof(HashSet<>)] = typeof(HashSet<>),
        [typeof(Queue<>)] = typeof(Queue<>),
        [typeof(Stack<>)] = typeof(Stack<>),
        [typeof(IDictionary<,>)] = typeof(Dictionary<,>),
        [typeof(IReadOnlyDictionary<,>)] = typeof(Dictionary<,>),
        [typeof(Dictionary<,>)] = typeof(Dictionary<,>),
        [typeof(IImmutableList<>)] = typeof(ImmutableList<>),
        [typeof(IImmutableSet<>)] = typeof(ImmutableHashSet<>),
        [typeof(IImmutableQueue<>)] = typeof(ImmutableQueue<>),
        [typeof(IImmutableStack<>)] = typeof(ImmutableStack<>),
        [typeof(IImmutableDictionary<,>)] = typeof(ImmutableDictionary<,>),
        [typeof(ImmutableArray<>)] = typeof(ImmutableArray<>),
        [typeof(ImmutableList<>)] = typeof(ImmutableList<>),
        [typeof(ImmutableHashSet<>)] = typeof(ImmutableHashSet<>),
        [typeof(ImmutableSortedSet<>)] = typeof(ImmutableSortedSet<>),
        [typeof(ImmutableQueue<>)] = typeof(ImmutableQueue<>),
        [typeof(ImmutableStack<>)] = typeof(ImmutableStack<>),
        [typeof(ImmutableDictionary<,>)] = typeof(ImmutableDictionary<,>),
        [typeof(ImmutableSortedDictionary<,>)] = typeof(ImmutableSortedDictionary<,>)
    };

    private static readonly Dictionary<Type, Type> ImmutableFactories = new()
    {
        [typeof(ImmutableArray<>)] = typeof(ImmutableArray),
        [typeof(ImmutableList<>)] = typeof(ImmutableList),
        [typeof(ImmutableHashSet<>)] = typeof(ImmutableHashSet),
        [typeof(ImmutableSortedSet<>)] = typeof(ImmutableSortedSet),
        [typeof(ImmutableStack<>)] = typeof(ImmutableStack),
        [typeof(ImmutableQueue<>)] = typeof(ImmutableQueue),
        [typeof(ImmutableDictionary<,>)] = typeof(ImmutableDictionary),
        [typeof(ImmutableSortedDictionary<,>)] = typeof(ImmutableSortedDictionary)
    };

    private Contracts(PrismOptions options)
    {
        Options = options;
        if (options.MaxDepth is < 1 or > 128 || options.MaxBytes < 1 ||
            options.MaxCollectionLength < 1 || options.MaxValues < 1)
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid Prism resource limits.");
        if (options.EncryptionKey.Length is not (0 or 16 or 24 or 32))
            throw new ArgumentException("AES-GCM keys require 16, 24 or 32 bytes.", nameof(options));

        converters = new();
        foreach (var converter in options.Converters)
        {
            if (converter is null || converter.TargetType is null || string.IsNullOrWhiteSpace(converter.WireId) ||
                !converters.TryAdd(converter.TargetType, converter))
                throw new PrismContractException("Invalid or duplicate converter.");
            if (HasExcludedMembers(converter.TargetType))
                throw new PrismContractException("Converters cannot override an excluded member contract.");
        }

        derived = options.DerivedTypes.GroupBy(x => x.BaseType).ToDictionary(
            x => x.Key,
            x => x.OrderBy(y => y.Discriminator, StringComparer.Ordinal).ToArray());
        foreach (var (baseType, entries) in derived)
        {
            if (entries.Any(x => x.DerivedType == baseType || !baseType.IsAssignableFrom(x.DerivedType) ||
                                 x.DerivedType.IsAbstract || x.DerivedType.ContainsGenericParameters ||
                                 string.IsNullOrWhiteSpace(x.Discriminator)) ||
                entries.Select(x => x.DerivedType).Distinct().Count() != entries.Length ||
                entries.Select(x => x.Discriminator).Distinct(StringComparer.Ordinal).Count() != entries.Length)
                throw new PrismContractException("Invalid or duplicate derived type registration.");
        }
    }

    public PrismOptions Options { get; }
    public StringComparer MemberComparer => Options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    public static Contracts For(PrismOptions? options) => Cache.GetValue(options ?? Defaults, x => new Contracts(x));
    public Shape Get(Type type) => shapes.GetOrAdd(type, static (key, owner) => owner.Build(key), this);
    public PrismDerivedType[] Derived(Type type) => derived.GetValueOrDefault(type) ?? [];

    public static object CreateImmutable(Type collection, Type itemType, IEnumerable items)
    {
        var method = ImmutableFactories[collection.GetGenericTypeDefinition()].GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.Name == "CreateRange" && x.GetParameters().Length == 1)
            .Select(x => x.MakeGenericMethod(collection.GetGenericArguments()))
            .Single(x => x.GetParameters()[0].ParameterType == typeof(IEnumerable<>).MakeGenericType(itemType));
        return method.Invoke(null, [items])!;
    }

    private Shape Build(Type type)
    {
        if (type.IsPointer || type.IsFunctionPointer || type.IsByRef || type.IsByRefLike || type.ContainsGenericParameters || type == typeof(Type) ||
            typeof(Delegate).IsAssignableFrom(type) || typeof(MemberInfo).IsAssignableFrom(type))
            throw new PrismContractException("Unsupported CLR type.");
        if (converters.TryGetValue(type, out var converter))
            return new(type, ShapeKind.Converter) { Converter = converter };
        if (Primitives.TryGetValue(type, out var primitive))
            return new(type, ShapeKind.Scalar) { Primitive = primitive };
        if (type.IsEnum)
            return new(type, ShapeKind.Enum) { Element = Enum.GetUnderlyingType(type) };
        if (Nullable.GetUnderlyingType(type) is { } underlying)
            return new(type, ShapeKind.Nullable) { Element = underlying };
        if (type.IsArray)
            return new(type, ShapeKind.Array) { Element = type.GetElementType() };
        if (type.IsGenericType && Collections.TryGetValue(type.GetGenericTypeDefinition(), out var collection))
        {
            var types = type.GetGenericArguments();
            return new(type, types.Length == 2 ? ShapeKind.Dictionary : ShapeKind.Sequence)
            {
                CollectionType = collection.MakeGenericType(types),
                IsImmutable = ImmutableFactories.ContainsKey(collection),
                Key = types.Length == 2 ? types[0] : null,
                Element = types[^1]
            };
        }
        if (type == typeof(object) || type.IsInterface)
            return new(type, ShapeKind.Untyped);
        if (typeof(IEnumerable).IsAssignableFrom(type))
            throw new PrismContractException("Collection type requires a converter.");
        return BuildObject(type);
    }

    private Shape BuildObject(Type type)
    {
        var slots = new List<Slot>();
        var excluded = new HashSet<string>(MemberComparer);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var member in Members(type))
        {
            if (!seen.Add(member.Name))
                continue;
            var name = Options.PropertyNamingPolicy?.ConvertName(member.Name) ?? member.Name;
            if (IsExcluded(member) || Options.ExcludeMember?.Invoke(type, member) == true)
            {
                excluded.Add(name);
                continue;
            }

            switch (member)
            {
                case FieldInfo field when (field.IsPublic || Options.IncludeNonPublicMembers) &&
                                          !field.IsDefined(typeof(CompilerGeneratedAttribute), false) &&
                                          !typeof(Delegate).IsAssignableFrom(field.FieldType):
                    slots.Add(new(name, field, field.FieldType, !field.IsInitOnly));
                    break;
                case PropertyInfo property when property.GetIndexParameters().Length == 0 && !property.PropertyType.IsByRef &&
                                                property.GetMethod is { } getter &&
                                                (getter.IsPublic || Options.IncludeNonPublicMembers) &&
                                                !typeof(Delegate).IsAssignableFrom(property.PropertyType):
                    slots.Add(new(name, property, property.PropertyType,
                        property.SetMethod is { } setter && (setter.IsPublic || Options.IncludeNonPublicMembers)));
                    break;
            }
        }

        var constructor = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public |
                                               (Options.IncludeNonPublicMembers ? BindingFlags.NonPublic : 0))
            .Where(x => x.GetParameters().All(p => p.HasDefaultValue || slots.Any(s => Matches(p, s))))
            .OrderByDescending(x => x.GetParameters().Count(p => slots.Any(s => !s.Writable && Matches(p, s))))
            .ThenByDescending(x => x.GetParameters().Count(p => slots.Any(s => Matches(p, s))))
            .ThenBy(x => x.GetParameters().Length)
            .ThenBy(x => string.Join("|", x.GetParameters().Select(p => p.ParameterType.FullName)), StringComparer.Ordinal)
            .FirstOrDefault();
        var parameters = constructor?.GetParameters() ?? [];
        var selected = slots.Where(x => x.Writable || parameters.Any(p => Matches(p, x)))
            .OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        var names = new HashSet<string>(excluded, MemberComparer);
        if (selected.Any(x => !names.Add(x.Name)))
            throw new PrismContractException("Member names collide in the serialization contract.");
        return new(type, ShapeKind.Object)
        {
            Slots = selected,
            SlotNames = selected.Select(x => x.Name).ToHashSet(MemberComparer),
            Constructor = constructor,
            ConstructorParameters = parameters,
            CreateDefault = constructor is { IsPublic: true } && parameters.Length == 0 && type.IsVisible &&
                            RuntimeFeature.IsDynamicCodeSupported
                ? Expression.Lambda<Func<object>>(Expression.Convert(Expression.New(constructor), typeof(object))).Compile()
                : null,
            Parameters = parameters.Select(p => Array.FindIndex(selected, s => Matches(p, s))).ToArray(),
            Excluded = excluded
        };
    }

    private static bool Matches(ParameterInfo parameter, Slot slot) =>
        parameter.ParameterType == slot.Type && string.Equals(parameter.Name, slot.Member.Name, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<MemberInfo> Members(Type type)
    {
        for (var declaring = type; declaring is not null; declaring = declaring.BaseType)
        {
            foreach (var member in declaring.GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Instance |
                                                        BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (member is FieldInfo or PropertyInfo)
                    yield return member;
            }
        }
    }

    private bool HasExcludedMembers(Type type) =>
        Members(type).Any(x => IsExcluded(x) || Options.ExcludeMember?.Invoke(type, x) == true);

    private static bool IsExcluded(MemberInfo member)
    {
        if (Attribute.IsDefined(member, typeof(NonSerializeAttribute), true) ||
            Attribute.IsDefined(member, typeof(NonSerializedAttribute), true))
            return true;
        if (member is not PropertyInfo property || (property.GetMethod ?? property.SetMethod) is not { IsVirtual: true } accessor)
            return false;
        var definition = accessor.GetBaseDefinition();
        for (var type = property.DeclaringType?.BaseType; type is not null; type = type.BaseType)
        {
            foreach (var candidate in type.GetProperties(BindingFlags.Instance | BindingFlags.Public |
                                                         BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if ((candidate.GetMethod ?? candidate.SetMethod)?.GetBaseDefinition() == definition &&
                    Attribute.IsDefined(candidate, typeof(NonSerializeAttribute), false))
                    return true;
            }
        }
        return false;
    }

    public static object? Default(Type type) => type.IsValueType ? Activator.CreateInstance(type) : null;
    public static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
}
