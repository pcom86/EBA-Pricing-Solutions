#nullable enable

using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.StateGraph;

public sealed class ReachableStateGraph
{
    private readonly List<StateGraphNode> _nodes = [];
    private readonly Type[] _domainTypes = typeof(AppState).Assembly.GetTypes();

    public static IReadOnlyList<StateGraphNode> DiscoverPersistenceRoot()
    {
        var root = typeof(StatePersistence).GetMethod(nameof(StatePersistence.SaveStateToDocument))!
            .GetParameters()[0].ParameterType;
        var bytesRoot = typeof(StatePersistence).GetMethod(nameof(StatePersistence.SaveStateBytesAsync))!
            .GetParameters()[0].ParameterType;
        if (root != bytesRoot)
            throw new InvalidOperationException($"Persistence entry points have different roots: {root}, {bytesRoot}.");
        return new ReachableStateGraph().Discover(root);
    }

    public IReadOnlyList<StateGraphNode> Discover(Type root)
    {
        _nodes.Clear();
        WalkType(root, root.Name, []);
        return _nodes.OrderBy(node => node.Path, StringComparer.Ordinal).ToArray();
    }

    private void WalkType(Type type, string path, HashSet<Type> ancestors)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (IsScalar(type) || typeof(JsonNode).IsAssignableFrom(type) || type == typeof(ProductRegistry))
            return;
        if (TryCollection(type, path, ancestors))
            return;
        if (type.Assembly != typeof(AppState).Assembly)
            return;
        if (type.IsInterface || type.IsAbstract)
        {
            var implementations = _domainTypes.Where(candidate =>
                !candidate.IsAbstract && !candidate.IsInterface && type.IsAssignableFrom(candidate))
                .OrderBy(candidate => candidate.FullName, StringComparer.Ordinal).ToArray();
            if (implementations.Length == 0)
                _nodes.Add(new(path + "<unresolved>", type.FullName!, "(implementation)", TypeName(type), "unresolved implementation"));
            foreach (var implementation in implementations)
            {
                _nodes.Add(new($"{path}<{implementation.Name}>", type.FullName!, "(implementation)",
                    TypeName(implementation), "candidate implementation"));
                WalkType(implementation, $"{path}<{implementation.Name}>", ancestors);
            }
            return;
        }
        if (!ancestors.Add(type))
            return;
        foreach (var member in Members(type))
        {
            var memberPath = $"{path}.{member.Name}";
            var valueType = member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;
            var shape = member is PropertyInfo indexer && indexer.GetIndexParameters().Length != 0
                ? "indexer: unresolved" : Shape(valueType, ancestors);
            _nodes.Add(new(memberPath, member.DeclaringType!.FullName!, member.Name, TypeName(valueType), shape));
            WalkType(valueType, memberPath, ancestors);
        }
        ancestors.Remove(type);
    }

    private bool TryCollection(Type type, string path, HashSet<Type> ancestors)
    {
        if (type.IsArray)
        {
            WalkType(type.GetElementType()!, path + "[]", ancestors);
            return true;
        }
        var interfaces = type.GetInterfaces().Append(type).Where(item => item.IsGenericType).ToArray();
        var dictionary = interfaces.FirstOrDefault(item =>
            item.GetGenericTypeDefinition() == typeof(IDictionary<,>)
            || item.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>));
        if (dictionary is not null)
        {
            var arguments = dictionary.GetGenericArguments();
            _nodes.Add(new(path + "{key}", TypeName(type), "(key)", TypeName(arguments[0]), Shape(arguments[0], ancestors)));
            _nodes.Add(new(path + "[value]", TypeName(type), "(value)", TypeName(arguments[1]), Shape(arguments[1], ancestors)));
            WalkType(arguments[0], path + "{key}", ancestors);
            WalkType(arguments[1], path + "[value]", ancestors);
            return true;
        }
        var enumerable = interfaces.FirstOrDefault(item =>
            item.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        if (enumerable is null || type == typeof(string))
            return false;
        WalkType(enumerable.GetGenericArguments()[0], path + "[]", ancestors);
        return true;
    }

    private static IEnumerable<MemberInfo> Members(Type type)
    {
        var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(property => property.GetMethod is not null);
        var propertyNames = properties.Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        var fields = Fields(type).Where(field => !IsRepresentedBackingField(field, propertyNames));
        return properties.Cast<MemberInfo>().Concat(fields).OrderBy(member => member.Name, StringComparer.Ordinal);
    }

    private static IEnumerable<FieldInfo> Fields(Type type)
    {
        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
            foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                yield return field;
    }

    private static bool IsRepresentedBackingField(FieldInfo field, HashSet<string> properties)
    {
        const string suffix = ">k__BackingField";
        return field.Name.StartsWith('<') && field.Name.EndsWith(suffix, StringComparison.Ordinal)
            && properties.Contains(field.Name[1..^suffix.Length]);
    }

    private static string Shape(Type original, HashSet<Type> ancestors)
    {
        var type = Nullable.GetUnderlyingType(original) ?? original;
        if (IsScalar(type)) return "scalar";
        if (typeof(JsonNode).IsAssignableFrom(type)) return "opaque JSON";
        if (type == typeof(ProductRegistry)) return "registry dependency";
        if (type.IsArray || typeof(IEnumerable).IsAssignableFrom(type)) return "collection";
        if (type.IsInterface || type.IsAbstract) return "polymorphic";
        if (type.Assembly != typeof(AppState).Assembly) return "external opaque";
        return ancestors.Contains(type) ? "cycle" : "object";
    }

    private static bool IsScalar(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
        || type == typeof(DateOnly) || type == typeof(DateTime) || type == typeof(DateTimeOffset)
        || type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(Guid);

    private static string TypeName(Type type)
    {
        if (type.IsArray) return TypeName(type.GetElementType()!) + "[]";
        if (!type.IsGenericType) return type.FullName ?? type.Name;
        return $"{type.GetGenericTypeDefinition().FullName!.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(TypeName))}>";
    }
}
