using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Soenneker.Swashbuckle.SchemaFilters.EnumValues;

/// <summary>Maps enum-like model types to their string values in OpenAPI schemas.</summary>
public sealed class EnumValueSchemaFilter : ISchemaFilter
{
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> _fields = new();
    private readonly Func<Type, List<JsonNode>?>? _discover;
    private readonly Dictionary<Type, string[]>? _values;

    /// <summary>Discovers enum fields at runtime. Use explicit value registrations when trimming.</summary>
    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields. Supply an explicit type-to-values map.")]
    public EnumValueSchemaFilter() => _discover = Discover;

    /// <summary>Uses statically registered schema values without reflection.</summary>
    public EnumValueSchemaFilter(IReadOnlyDictionary<Type, IReadOnlyList<string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.GetType() == typeof(Dictionary<Type, IReadOnlyList<string>>))
        {
            _values = new Dictionary<Type, string[]>(values.Count);
            foreach (var pair in (Dictionary<Type, IReadOnlyList<string>>)values)
                _values.Add(pair.Key, pair.Value.ToArray());
        }
        else
            _values = values.ToDictionary(static pair => pair.Key, static pair => pair.Value.ToArray());
    }

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema mutable)
            return;

        List<JsonNode>? nodes;
        if (_values is not null)
        {
            if (!_values.TryGetValue(context.Type, out string[]? values))
                return;

            nodes = new List<JsonNode>(values.Length);
            foreach (string value in values)
                nodes.Add(JsonValue.Create(value)!);
        }
        else
        {
            nodes = _discover!(context.Type);
            if (nodes is null)
                return;
        }

        mutable.Type = JsonSchemaType.String;
        mutable.Enum = nodes;
        mutable.Properties = null;
    }

    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields.")]
    private static List<JsonNode>? Discover(Type type)
    {
        if (!type.IsClass)
            return null;

        if (!_fields.TryGetValue(type, out FieldInfo[]? fields))
            fields = _fields.GetValue(type, DiscoverFields);
        if (fields is null)
            return null;

        // Read current field values even when the type metadata has already been discovered.
        var values = new List<JsonNode>(fields.Length);
        foreach (FieldInfo field in fields)
        {
            if (field.GetValue(null)?.ToString() is { } value)
                values.Add(JsonValue.Create(value)!);
        }
        return values;
    }

    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields.")]
    private static FieldInfo[] DiscoverFields(Type type)
    {
        IList<CustomAttributeData> attributes = type.GetCustomAttributesData();
        for (int i = 0, count = attributes.Count; i < count; i++)
        {
            string name = attributes[i].AttributeType.Name;
            if (name.StartsWith("EnumValueAttribute", StringComparison.Ordinal))
                return GetEnumFields(type);
        }

        return null!;
    }

    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields.")]
    private static FieldInfo[] GetEnumFields(Type type)
    {
        FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        int firstOther = 0;
        while (firstOther < fields.Length && fields[firstOther].FieldType == type)
            firstOther++;
        if (firstOther == fields.Length)
            return fields;

        // Remember matches after the first unrelated field without retaining unrelated metadata.
        int remaining = fields.Length - firstOther - 1;
        if (remaining == 0)
            return firstOther == 0 ? [] : fields[..firstOther];

        if (remaining <= 256)
            return SelectFields(fields, type, firstOther, stackalloc int[remaining]);

        int[] indices = ArrayPool<int>.Shared.Rent(remaining);
        try
        {
            return SelectFields(fields, type, firstOther, indices);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(indices);
        }
    }

    private static FieldInfo[] SelectFields(FieldInfo[] fields, Type type, int firstOther, Span<int> indices)
    {
        int count = 0;
        for (int i = firstOther + 1; i < fields.Length; i++)
        {
            if (fields[i].FieldType == type)
                indices[count++] = i;
        }

        if (count == 0)
            return firstOther == 0 ? [] : fields[..firstOther];

        var matches = new FieldInfo[firstOther + count];
        fields.AsSpan(0, firstOther).CopyTo(matches);
        for (int i = 0; i < count; i++)
            matches[firstOther + i] = fields[indices[i]];
        return matches;
    }
}
