using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ComplianceWatch.Platform.Http;

/// <summary>
/// Publishes a field as not required, as the Django contract did for a field with a default:
/// the server still always sends it, but a client may not rely on that.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OptionalAttribute : Attribute;

/// <summary>
/// Publishes a field of free-form JSON (a JsonElement or JsonNode) as the shape it holds: the
/// schema of the one type given, or a value of any of the types given.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PublishedAsAttribute(params Type[] types) : Attribute
{
    public IReadOnlyList<Type> Types { get; } = types;
}

/// <summary>
/// Publishes a field's schema (a list's items) as the named component, where Django named it:
/// its allowed values, its <see cref="PublishedAsAttribute"/> shape or its own schema.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ComponentAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>
/// Brings the published contract in line with Django's where the generator cannot see the
/// rule. <see cref="AllowedValuesAttribute"/> on a property or a route parameter becomes the
/// schema's <c>enum</c> (on the items of a list), which the generator does not do on its own
/// (https://learn.microsoft.com/aspnet/core/fundamentals/openapi/include-metadata: "The
/// [AllowedValues] attribute does not set the enum values of a property").
/// <see cref="OptionalAttribute"/> takes a field out of <c>required</c>; <see
/// cref="PublishedAsAttribute"/> and <see cref="ComponentAttribute"/> give free-form JSON its
/// shape and a schema its Django name. A map, or a record that keeps unknown fields, publishes
/// that it takes any field. Only the contract changes: the logic validates values as it did,
/// and the attributes are not run as validators.
/// </summary>
public sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    public async Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo;
        if (type.Kind == JsonTypeInfoKind.Dictionary && schema.AdditionalProperties is null
            || type.Kind == JsonTypeInfoKind.Object && type.Type.GetProperties().Any(p => p.IsDefined(typeof(JsonExtensionDataAttribute))))
            schema.AdditionalProperties = new OpenApiSchema();

        if (type.Kind == JsonTypeInfoKind.Object && schema.Properties is { Count: > 0 })
            foreach (var property in type.Properties)
                if (schema.Properties.TryGetValue(property.Name, out var published))
                    schema.Properties[property.Name] = await Property(schema, property, published, context, cancellationToken);

        if ((context.ParameterDescription?.ParameterDescriptor as IParameterInfoParameterDescriptor)?.ParameterInfo is { } parameter)
        {
            // An optional text, id or date filter takes null, as Django's did, so a client may pass null to leave it out. A
            // switch, a number (the page's limit and offset), a list or a filter with a default reads its default instead,
            // unless [AllowNull] says it takes null too.
            if (context.ParameterDescription.Source == BindingSource.Query && schema.Type is { } kind && !kind.HasFlag(JsonSchemaType.Null)
                && !parameter.ParameterType.IsArray
                && (parameter.IsDefined(typeof(AllowNullAttribute))
                    || (kind & (JsonSchemaType.Boolean | JsonSchemaType.Integer | JsonSchemaType.Number)) == 0
                    && !parameter.IsDefined(typeof(DefaultValueAttribute))
                    && new NullabilityInfoContext().Create(parameter).ReadState == NullabilityState.Nullable))
                schema.Type = kind | JsonSchemaType.Null;
            if (Attribute<AllowedValuesAttribute>(parameter) is { } values) schema.Enum = Values(values, schema.Type);
        }
    }

    private static async Task<IOpenApiSchema> Property(OpenApiSchema parent, JsonPropertyInfo property, IOpenApiSchema published, OpenApiSchemaTransformerContext context, CancellationToken ct)
    {
        var attributes = property.AttributeProvider;
        if (Attribute<OptionalAttribute>(attributes) is not null) parent.Required?.Remove(property.Name);
        var allowed = Attribute<AllowedValuesAttribute>(attributes);
        var shape = Attribute<PublishedAsAttribute>(attributes);
        var component = Attribute<ComponentAttribute>(attributes);
        if (allowed is null && shape is null && component is null) return published;

        // A list's values are its items; free-form JSON (a reference to JsonElement or JsonNode) has no schema of its own.
        var own = published as OpenApiSchema;
        var list = own?.Type?.HasFlag(JsonSchemaType.Array) == true && shape is null;
        if (allowed is not null && shape is null && component is null && own is not null)
        {
            if (list) own.Items = new OpenApiSchema { Type = JsonSchemaType.String, Enum = Values(allowed, null) };
            else own.Enum = Values(allowed, own.Type);
            return own;
        }

        IOpenApiSchema value = allowed is not null ? new OpenApiSchema { Type = JsonSchemaType.String, Enum = Values(allowed, null) }
            : shape is not null ? await Shape(shape, context, ct)
            : (list ? own!.Items : own) ?? new OpenApiSchema();
        if (component is not null)
        {
            // The generator turns a schema with this id into a component of that name and a reference to it.
            var named = value as OpenApiSchema ?? new OpenApiSchema();
            named.Metadata ??= new Dictionary<string, object>();
            named.Metadata["x-schema-id"] = component.Name;
            if (own?.Description is { } description) named.Metadata["x-ref-description"] = description;
            if (own?.Default is { } fallback) named.Metadata["x-ref-default"] = fallback.DeepClone();
            value = named;
        }
        if (list)
        {
            own!.Items = value;
            return own;
        }
        if (property.IsGetNullable) return new OpenApiSchema { AnyOf = [value, new OpenApiSchema { Type = JsonSchemaType.Null }], Description = own?.Description };
        if (value is OpenApiSchema inline && component is null) inline.Description = own?.Description;
        return value;
    }

    private static async Task<IOpenApiSchema> Shape(PublishedAsAttribute shape, OpenApiSchemaTransformerContext context, CancellationToken ct)
    {
        var members = new List<IOpenApiSchema>();
        foreach (var t in shape.Types) members.Add(await context.GetOrCreateSchemaAsync(t, null, ct));
        return members.Count == 1 ? members[0] : new OpenApiSchema { AnyOf = members };
    }

    private static List<JsonNode> Values(AllowedValuesAttribute allowed, JsonSchemaType? type)
    {
        List<JsonNode> values = [.. allowed.Values.Select(v => JsonValue.Create(v?.ToString()!))];
        if (type?.HasFlag(JsonSchemaType.Null) == true) values.Add(null!);
        return values;
    }

    private static T? Attribute<T>(ICustomAttributeProvider? provider) where T : Attribute =>
        provider?.GetCustomAttributes(typeof(T), inherit: true).OfType<T>().FirstOrDefault();
}
