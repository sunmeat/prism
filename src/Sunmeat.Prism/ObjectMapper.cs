using System.Collections;
using System.Reflection;
using System.Text.Json;

namespace Sunmeat.Prism;

internal sealed class ObjectMapper(Contracts contracts, bool binary)
{
    private readonly Budget budget = new(contracts.Options);
    private readonly HashSet<object> active = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, int> written = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, object> read = new();
    private bool References => binary && contracts.Options.PreserveReferences;

    public Value? Project(Type type, object? source) => Project(type, source, 0);
    public object? Bind(Type type, Value? value) => Bind(type, value, 0);

    private Value? Project(Type type, object? source, int depth)
    {
        budget.Visit(depth);
        if (source is null)
        {
            EnsureNullable(type);
            return null;
        }

        var shape = contracts.Get(type);
        if (shape.Kind == ShapeKind.Nullable)
            shape = contracts.Get(shape.Element!);
        var variants = contracts.Derived(shape.Type);
        var index = -1;
        var runtimeType = source.GetType();
        if (runtimeType != shape.Type)
        {
            for (var i = 0; i < variants.Length; i++)
            {
                if (variants[i].DerivedType != runtimeType)
                    continue;
                index = i;
                shape = contracts.Get(runtimeType);
                break;
            }
            if (index < 0 && shape.Kind is not (ShapeKind.Sequence or ShapeKind.Dictionary or ShapeKind.Converter))
                throw new PrismContractException("The runtime subtype requires an explicit registration.");
        }

        var track = shape.Trackable && References;
        if (track && written.TryGetValue(source, out var existing))
            return new Reference(existing);
        var id = track ? written.Count : -1;
        if (track)
            written.Add(source, id);

        var traversed = !shape.Type.IsValueType &&
                        shape.Kind is ShapeKind.Object or ShapeKind.Array or ShapeKind.Sequence or ShapeKind.Dictionary;
        if (traversed && !active.Add(source))
            throw new PrismContractException("A cycle requires reference preservation and mutable contracts.");

        Value? value;
        try
        {
            value = ProjectContent(shape, source, depth);
        }
        finally
        {
            if (traversed)
                active.Remove(source);
        }

        if (variants.Length != 0)
        {
            if (binary)
                value = new Variant(index + 1, value);
            else
            {
                var envelope = JsonValues.Object();
                if (index >= 0)
                    envelope.Items.Add("$type", new Scalar(Token.String, variants[index].Discriminator));
                envelope.Items.Add("$value", value);
                value = envelope;
            }
        }

        return track ? new Define(id, value) : value;
    }

    private Value? ProjectContent(Shape shape, object source, int depth)
    {
        switch (shape.Kind)
        {
            case ShapeKind.Scalar:
                if (shape.Primitive == Primitive.String)
                    budget.AddBytes(BinaryInput.Utf8.GetByteCount((string)source));
                else if (shape.Primitive == Primitive.Bytes)
                    budget.AddBytes(((byte[])source).Length);
                else if (!binary && shape.Primitive == Primitive.Char && char.IsSurrogate((char)source))
                    throw new PrismDataException("Text formats cannot encode an isolated UTF-16 surrogate.");
                return binary ? new Atom(source) : Scalars.Write(shape.Primitive, source);
            case ShapeKind.Enum:
                if (!binary && contracts.Options.EnumsAsStrings)
                    return new Scalar(Token.String, source.ToString()!);
                var primitive = contracts.Get(shape.Element!).Primitive;
                var underlying = Convert.ChangeType(source, shape.Element!, Contracts.Invariant);
                return binary ? new Atom(underlying) : Scalars.Write(primitive, underlying);
            case ShapeKind.Converter:
                var converted = shape.Converter!.Write(source);
                if (converted.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                    throw new PrismContractException("A converter must write a non-null representation for a non-null value.");
                budget.AddBytes(BinaryInput.Utf8.GetByteCount(converted.GetRawText()));
                return JsonValues.Read(converted, budget, depth + 1);
            case ShapeKind.Array when !shape.Type.IsSZArray:
                return ProjectRect((Array)source, shape.Element!, depth);
            case ShapeKind.Array:
                return ProjectSequence((IEnumerable)source, shape.Element!, depth);
            case ShapeKind.Sequence:
                CheckComparer(shape, source);
                return ProjectSequence((IEnumerable)source, shape.Element!, depth);
            case ShapeKind.Dictionary:
                CheckComparer(shape, source);
                return ProjectDictionary(shape, (IEnumerable)source, depth);
            case ShapeKind.Object:
                if (!CanConstruct(shape))
                    throw new PrismContractException("No accessible matching constructor is available.");
                budget.Count(shape.Slots.Length);
                if (binary)
                {
                    var fields = new Value?[shape.Slots.Length];
                    for (var i = 0; i < fields.Length; i++)
                    {
                        var slot = shape.Slots[i];
                        fields[i] = Project(slot.Type, slot.Get(source), depth + 1);
                    }
                    return new ObjectSlots(fields);
                }

                var obj = JsonValues.Object();
                foreach (var slot in shape.Slots)
                {
                    var child = Project(slot.Type, slot.Get(source), depth + 1);
                    if (child is not null || !contracts.Options.OmitNullMembers)
                    {
                        budget.AddBytes(BinaryInput.Utf8.GetByteCount(slot.Name));
                        obj.Items.Add(slot.Name, child);
                    }
                }
                return obj;
            default:
                throw new PrismContractException("The declared type requires an explicit concrete subtype.");
        }
    }

    private Seq ProjectSequence(IEnumerable source, Type element, int depth)
    {
        var result = new List<Value?>();
        foreach (var item in source)
        {
            budget.Count(result.Count + 1);
            result.Add(Project(element, item, depth + 1));
        }
        return new Seq(result);
    }

    private Value ProjectDictionary(Shape shape, IEnumerable source, int depth)
    {
        var keyType = shape.Key!;
        var itemType = typeof(KeyValuePair<,>).MakeGenericType(keyType, shape.Element!);
        var key = itemType.GetProperty("Key")!;
        var val = itemType.GetProperty("Value")!;
        if (keyType == typeof(string))
        {
            var map = JsonValues.Object();
            foreach (var item in source)
            {
                budget.Count(map.Items.Count + 1);
                var name = (string)key.GetValue(item)!;
                budget.Visit(depth + 1);
                budget.AddBytes(BinaryInput.Utf8.GetByteCount(name));
                if (!map.Items.TryAdd(name, Project(shape.Element!, val.GetValue(item), depth + 1)))
                    throw new PrismContractException("Duplicate dictionary key.");
            }
            return map;
        }

        var pairs = new List<Value?>();
        foreach (var item in source)
        {
            budget.Count(pairs.Count + 1);
            pairs.Add(new Seq([Project(keyType, key.GetValue(item), depth + 1), Project(shape.Element!, val.GetValue(item), depth + 1)]));
        }
        return new Seq(pairs);
    }

    private Value ProjectRect(Array source, Type element, int depth)
    {
        var lengths = new int[source.Rank];
        var lower = new int[source.Rank];
        for (var i = 0; i < lengths.Length; i++)
        {
            lengths[i] = source.GetLength(i);
            lower[i] = source.GetLowerBound(i);
            budget.Dimension(lengths[i], lower[i]);
        }
        var items = ProjectSequence(source, element, depth);
        if (binary)
            return new Rect(lengths, lower, items);
        return new Map(new()
        {
            ["lengths"] = Dimensions(lengths),
            ["lowerBounds"] = Dimensions(lower),
            ["items"] = items
        });
    }

    private static Seq Dimensions(int[] numbers) =>
        new(numbers.Select(x => (Value?)new Scalar(Token.Number, x.ToString(Contracts.Invariant))).ToList());

    private object? Bind(Type type, Value? value, int depth)
    {
        budget.Visit(depth);
        if (value is Reference reference)
        {
            if (!References || !read.TryGetValue(reference.Id, out var target) || !type.IsInstanceOfType(target) ||
                (target.GetType() != type && contracts.Get(type).Kind is not (ShapeKind.Sequence or ShapeKind.Dictionary) &&
                 !contracts.Derived(type).Any(x => x.DerivedType == target.GetType())))
                throw new PrismDataException("Invalid reference.");
            return target;
        }

        var id = -1;
        if (value is Define definition)
        {
            id = definition.Id;
            value = definition.Content;
        }
        var shape = contracts.Get(type);
        if (shape.Kind == ShapeKind.Nullable)
            shape = contracts.Get(shape.Element!);

        var variants = contracts.Derived(shape.Type);
        if (value is not null && variants.Length != 0)
        {
            int index;
            if (binary)
            {
                var variant = value as Variant ?? throw new PrismDataException("Invalid polymorphic value.");
                index = variant.Index - 1;
                value = variant.Content;
            }
            else
            {
                if (value is not Map envelope || !envelope.Items.TryGetValue("$value", out value) ||
                    envelope.Items.Count != (envelope.Items.ContainsKey("$type") ? 2 : 1))
                    throw new PrismDataException("Invalid polymorphic value.");
                index = -1;
                if (envelope.Items.TryGetValue("$type", out var discriminator))
                {
                    index = Array.FindIndex(variants, x => x.Discriminator == JsonValues.Text(discriminator));
                    if (index == -1)
                        throw new PrismDataException("Unknown subtype discriminator.");
                }
            }

            if (index < -1 || index >= variants.Length)
                throw new PrismDataException("Unknown subtype discriminator.");
            if (index >= 0)
                shape = contracts.Get(variants[index].DerivedType);
        }

        if (id >= 0 && (!References || !shape.Trackable || value is null))
            throw new PrismDataException("Invalid reference definition.");
        if (value is null)
        {
            if (shape.Kind == ShapeKind.Converter && Nullable.GetUnderlyingType(type) is null && type.IsValueType)
                return ReadConverter(shape, null);
            EnsureNullable(type);
            return null;
        }

        switch (shape.Kind)
        {
            case ShapeKind.Scalar:
                var scalar = binary ? ((Atom)value).Data : Scalars.Read(shape.Primitive, value);
                Register(id, scalar);
                return scalar;
            case ShapeKind.Enum:
                if (!binary && value is Scalar { Token: Token.String } name)
                    return Enum.Parse(shape.Type, name.Text);
                var primitive = contracts.Get(shape.Element!).Primitive;
                return Enum.ToObject(shape.Type, binary ? ((Atom)value).Data : Scalars.Read(primitive, value));
            case ShapeKind.Converter:
                return ReadConverter(shape, value);
            case ShapeKind.Array:
                return BindArray(shape, value, id, depth);
            case ShapeKind.Sequence:
                return BindCollection(shape, RequireSeq(value), id, depth);
            case ShapeKind.Dictionary:
                return BindDictionary(shape, value, id, depth);
            case ShapeKind.Object:
                return BindObject(shape, value, id, depth);
            default:
                throw new PrismDataException("An allowed concrete subtype is required.");
        }
    }

    private object ReadConverter(Shape shape, Value? value)
    {
        var result = shape.Converter!.Read(JsonValues.Element(value, contracts.Options));
        return result is not null && shape.Type.IsInstanceOfType(result)
            ? result
            : throw new PrismContractException("Converter returned an incompatible value.");
    }

    private Array BindArray(Shape shape, Value value, int id, int depth)
    {
        if (shape.Type.IsSZArray)
        {
            var list = RequireSeq(value);
            budget.Count(list.Items.Count);
            var array = Array.CreateInstance(shape.Element!, list.Items.Count);
            Register(id, array);
            for (var i = 0; i < list.Items.Count; i++)
                array.SetValue(Bind(shape.Element!, list.Items[i], depth + 1), i);
            return array;
        }

        var rectangle = value as Rect;
        if (rectangle is null && value is Map map && map.Items.Count == 3 &&
            map.Items.TryGetValue("lengths", out var lengths) && map.Items.TryGetValue("lowerBounds", out var lower) &&
            map.Items.TryGetValue("items", out var items))
            rectangle = new Rect(ParseDimensions(lengths), ParseDimensions(lower), RequireSeq(items));

        var rank = shape.Type.GetArrayRank();
        if (rectangle is null || rectangle.Lengths.Length != rank || rectangle.LowerBounds.Length != rank)
            throw new PrismDataException("Invalid array dimensions.");
        for (var i = 0; i < rank; i++)
            budget.Dimension(rectangle.Lengths[i], rectangle.LowerBounds[i]);
        var count = ArrayLength(rectangle.Lengths, budget);
        if (count != rectangle.Content.Items.Count)
            throw new PrismDataException("Array dimensions do not match the element count.");
        var destination = Array.CreateInstance(shape.Element!, rectangle.Lengths, rectangle.LowerBounds);
        Register(id, destination);
        var position = (int[])rectangle.LowerBounds.Clone();
        foreach (var item in rectangle.Content.Items)
        {
            destination.SetValue(Bind(shape.Element!, item, depth + 1), position);
            for (var axis = rank - 1; axis >= 0; axis--)
            {
                var last = (long)rectangle.LowerBounds[axis] + rectangle.Lengths[axis] - 1;
                if (position[axis] < last)
                {
                    position[axis]++;
                    break;
                }
                position[axis] = rectangle.LowerBounds[axis];
            }
        }
        return destination;
    }

    private static int[] ParseDimensions(Value? value) =>
        RequireSeq(value).Items.Select(x => int.Parse(JsonValues.Text(x), Contracts.Invariant)).ToArray();

    public static int ArrayLength(int[] lengths, Budget budget)
    {
        if (Array.IndexOf(lengths, 0) != -1)
            return 0;
        var product = 1;
        foreach (var length in lengths)
        {
            var next = (long)product * length;
            if (next > int.MaxValue)
                throw new PrismLimitException("Maximum array length exceeded.");
            product = (int)next;
            budget.Count(product);
        }
        return product;
    }

    private object BindCollection(Shape shape, Seq sequence, int id, int depth)
    {
        budget.Count(sequence.Items.Count);
        var collectionType = shape.CollectionType!;
        var definition = collectionType.GetGenericTypeDefinition();
        var reversed = definition == typeof(Stack<>) || definition == typeof(System.Collections.Immutable.ImmutableStack<>);
        var element = shape.Element!;
        var collection = shape.IsImmutable
            ? Activator.CreateInstance(typeof(List<>).MakeGenericType(element))!
            : Activator.CreateInstance(collectionType)!;
        Register(id, collection);
        var method = collection.GetType().GetMethod(definition == typeof(Queue<>) ? "Enqueue" :
            definition == typeof(Stack<>) ? "Push" : "Add", [element])!;
        var items = sequence.Items.Select(item => Bind(element, item, depth + 1));
        foreach (var item in reversed ? items.Reverse() : items)
        {
            if (method.Invoke(collection, [item]) is false)
                throw new PrismDataException("Duplicate set element.");
        }
        if (!shape.IsImmutable)
            return collection;
        var result = Contracts.CreateImmutable(collectionType, element, (IEnumerable)collection);
        if (result.GetType().GetProperty("Count")?.GetValue(result) is int count && count != sequence.Items.Count)
            throw new PrismDataException("Duplicate set element.");
        return result;
    }

    private object BindDictionary(Shape shape, Value value, int id, int depth)
    {
        var key = shape.Key!;
        var element = shape.Element!;
        var collection = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(key, element))!;
        Register(id, collection);
        if (key == typeof(string) && value is Map map)
        {
            budget.Count(map.Items.Count);
            foreach (var (name, item) in map.Items)
                collection.Add(name, Bind(element, item, depth + 1));
        }
        else if (key != typeof(string) && value is Seq pairs)
        {
            budget.Count(pairs.Items.Count);
            foreach (var entry in pairs.Items)
            {
                if (entry is not Seq { Items.Count: 2 } pair)
                    throw new PrismDataException("Invalid dictionary entry.");
                var itemKey = Bind(key, pair.Items[0], depth + 1) ?? throw new PrismDataException("Null dictionary key.");
                collection.Add(itemKey, Bind(element, pair.Items[1], depth + 1));
            }
        }
        else
        {
            throw new PrismDataException("Invalid dictionary.");
        }
        return shape.IsImmutable
            ? Contracts.CreateImmutable(shape.CollectionType!, typeof(KeyValuePair<,>).MakeGenericType(key, element), collection)
            : collection;
    }

    private object BindObject(Shape shape, Value value, int id, int depth)
    {
        if (!CanConstruct(shape))
            throw new PrismContractException("No accessible matching constructor is available.");
        var slots = value as ObjectSlots;
        Dictionary<string, Value?>? items = null;
        if (slots is null)
        {
            var map = value as Map ?? throw new PrismDataException("Expected an object.");
            items = new Dictionary<string, Value?>(map.Items, contracts.MemberComparer);
            if (contracts.Options.RejectUnknownMembers &&
                items.Keys.Any(x => !shape.SlotNames.Contains(x) && !shape.Excluded.Contains(x)))
                throw new PrismDataException("Unknown member.");
        }

        bool TryGet(int index, out Value? member)
        {
            if (slots is null)
                return items!.TryGetValue(shape.Slots[index].Name, out member);
            member = slots.Items[index];
            return true;
        }

        var parameters = shape.ConstructorParameters;
        var arguments = parameters.Length == 0 ? [] : new object?[parameters.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            var slot = shape.Parameters[i];
            var parameter = parameters[i];
            arguments[i] = slot >= 0 && TryGet(slot, out var member)
                ? Bind(parameter.ParameterType, member, depth + 1)
                : parameter.HasDefaultValue ? parameter.DefaultValue : Contracts.Default(parameter.ParameterType);
        }

        var obj = shape.CreateDefault is { } create ? create() :
            shape.Constructor?.Invoke(arguments) ?? Activator.CreateInstance(shape.Type)!;
        Register(id, obj);
        for (var i = 0; i < shape.Slots.Length; i++)
        {
            var slot = shape.Slots[i];
            if (slot.Writable && Array.IndexOf(shape.Parameters, i) < 0 && TryGet(i, out var member))
                slot.Set(obj, Bind(slot.Type, member, depth + 1));
        }
        return obj;
    }

    private static void CheckComparer(Shape shape, object source)
    {
        var comparer = source.GetType().GetProperty("KeyComparer")?.GetValue(source) ??
                       source.GetType().GetProperty("Comparer")?.GetValue(source);
        if (comparer is null)
            return;
        var key = shape.Key ?? shape.Element!;
        var equality = typeof(EqualityComparer<>).MakeGenericType(key).GetProperty("Default")!.GetValue(null);
        var ordering = typeof(Comparer<>).MakeGenericType(key).GetProperty("Default")!.GetValue(null);
        if (!ReferenceEquals(comparer, equality) && !ReferenceEquals(comparer, ordering) &&
            !(key == typeof(string) && ReferenceEquals(comparer, StringComparer.Ordinal) &&
              shape.CollectionType?.GetGenericTypeDefinition() != typeof(System.Collections.Immutable.ImmutableSortedDictionary<,>) &&
              shape.CollectionType?.GetGenericTypeDefinition() != typeof(System.Collections.Immutable.ImmutableSortedSet<>)))
            throw new PrismContractException("A non-default collection comparer requires a custom converter.");
    }

    private void Register(int id, object target)
    {
        if (id >= 0 && !read.TryAdd(id, target))
            throw new PrismDataException("Duplicate reference definition.");
    }

    private static Seq RequireSeq(Value? value) =>
        value as Seq ?? throw new PrismDataException("Expected a sequence.");

    private static bool CanConstruct(Shape shape) =>
        !shape.Type.IsAbstract && (shape.Type.IsValueType || shape.Constructor is not null);

    private static void EnsureNullable(Type type)
    {
        if (type.IsValueType && Nullable.GetUnderlyingType(type) is null)
            throw new PrismDataException("Null is invalid for the declared type.");
    }
}
