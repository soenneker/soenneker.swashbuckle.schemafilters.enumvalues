using Microsoft.OpenApi;
using Soenneker.Tests.Unit;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Soenneker.Swashbuckle.SchemaFilters.EnumValues.Tests;

public sealed class EnumValueSchemaFilterTests : UnitTest
{
    [Test]
    public async System.Threading.Tasks.Task RegisteredValuesAreSnapshottedAndReapplied()
    {
        string[] names = ["first", "second"];
        var map = new System.Collections.Generic.Dictionary<System.Type, System.Collections.Generic.IReadOnlyList<string>>
        {
            [typeof(string)] = names
        };
        var filter = new EnumValueSchemaFilter(map);
        var context = new SchemaFilterContext(typeof(string), null!, new SchemaRepository(), null, null);
        names[0] = "changed";
        var schema = new OpenApiSchema();
        filter.Apply(schema, context);
        await Assert.That(schema.Enum![0]!.ToString()).IsEqualTo("first");
        schema.Enum.Clear();
        filter.Apply(schema, context);
        await Assert.That(schema.Enum!.Count).IsEqualTo(2);
    }

    [Test]
    public void Apply_should_ignore_schema_references()
    {
        var filter = new EnumValueSchemaFilter();
        var schema = new OpenApiSchemaReference("RequestDataOptions", new OpenApiDocument(), "3.0");
        var context = new SchemaFilterContext(typeof(string), null!, new SchemaRepository(), null, null);

        filter.Apply(schema, context);
    }
}
