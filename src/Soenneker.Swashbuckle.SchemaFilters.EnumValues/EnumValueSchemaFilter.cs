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
    private readonly Func<Type, IReadOnlyList<string>?> _values;

    /// <summary>Discovers enum fields at runtime. Use explicit value registrations when trimming.</summary>
    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields. Supply an explicit type-to-values map.")]
    public EnumValueSchemaFilter() => _values = Discover;

    /// <summary>Uses statically registered schema values without reflection.</summary>
    public EnumValueSchemaFilter(IReadOnlyDictionary<Type, IReadOnlyList<string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var snapshot = values.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value.ToArray());
        _values = type => snapshot.TryGetValue(type, out var result) ? result : null;
    }

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema mutable || _values(context.Type) is not { } values)
            return;
        mutable.Type = JsonSchemaType.String;
        var nodes = new List<JsonNode>(values.Count);
        for (int i = 0; i < values.Count; i++)
            nodes.Add(JsonValue.Create(values[i])!);

        mutable.Enum = nodes;
        mutable.Properties = null;
    }

    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields.")]
    private static IReadOnlyList<string>? Discover(Type type)
    {
        if (!type.IsClass)
            return null;

        FieldInfo[]? fields = _fields.GetValue(type, DiscoverFields);
        if (fields is null)
            return null;

        // Read current field values even when the type metadata has already been discovered.
        var values = new List<string>(fields.Length);
        foreach (FieldInfo field in fields)
        {
            if (field.GetValue(null)?.ToString() is { } value)
                values.Add(value);
        }
        return values;
    }

    [RequiresUnreferencedCode("Runtime schema discovery requires preserved enum fields.")]
    private static FieldInfo[] DiscoverFields(Type type)
    {
        if (!type.GetCustomAttributesData().Any(attribute => attribute.AttributeType.Name.StartsWith("EnumValueAttribute", StringComparison.Ordinal)))
            return null!;

        return type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(field => field.FieldType == type).ToArray();
    }

}
