using System;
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

        FieldInfo[]? fields = _fields.GetValue(type, DiscoverFields);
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
        if (!type.GetCustomAttributesData().Any(attribute => attribute.AttributeType.Name.StartsWith("EnumValueAttribute", StringComparison.Ordinal)))
            return null!;

        FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        int count = 0;
        foreach (FieldInfo field in fields)
        {
            if (field.FieldType == type)
                count++;
        }
        if (count == fields.Length)
            return fields;
        if (count == 0)
            return [];

        var matches = new FieldInfo[count];
        int index = 0;
        foreach (FieldInfo field in fields)
        {
            if (field.FieldType == type)
                matches[index++] = field;
        }
        return matches;
    }

}
