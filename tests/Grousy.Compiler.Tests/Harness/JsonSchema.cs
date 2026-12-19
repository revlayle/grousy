using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Grousy.Compiler.Tests;

/// <summary>
/// A JSON Schema (draft 2020-12) validator for the keywords <c>schema/project-1.json</c> uses, so that tests can check
/// project files against it without a NuGet package. A keyword it does not know throws, so the schema cannot rely on
/// one this validator would skip.
/// </summary>
public sealed class JsonSchema(JsonObject root)
{
    /// <summary>Keywords that only annotate: they never reject a value.</summary>
    private static readonly HashSet<string> Annotations = ["$schema", "$id", "title", "description", "examples"];

    /// <summary>The places in <paramref name="value"/> the schema rejects, as JSON pointers with the keyword; empty when it accepts it.</summary>
    public List<string> Errors(JsonNode? value)
    {
        var errors = new List<string>();
        Check(root, value, "", errors);
        return errors;
    }

    public bool Accepts(JsonNode? value) => Errors(value).Count == 0;

    private void Check(JsonNode schema, JsonNode? value, string at, List<string> errors)
    {
        if (schema.GetValueKind() is JsonValueKind.True) return;
        if (schema.GetValueKind() is JsonValueKind.False) { errors.Add($"{at}: false"); return; }
        var s = schema.AsObject();
        foreach (var (keyword, arg) in s)
        {
            switch (keyword)
            {
                case var k when Annotations.Contains(k): break;
                case "$defs": break;
                case "then" or "else": break;
                case "$ref": Check(Ref((string)arg!), value, at, errors); break;
                case "type":
                    // One type, or a list of them.
                    var types = arg is JsonArray list ? list.Select(t => (string)t!).ToList() : [(string)arg!];
                    if (!types.Any(t => TypeOf(value) == t || TypeOf(value) == "integer" && t == "number")) errors.Add($"{at}: type");
                    break;
                case "enum": if (!arg!.AsArray().Any(e => JsonNode.DeepEquals(e, value))) errors.Add($"{at}: enum"); break;
                case "const": if (!JsonNode.DeepEquals(arg, value)) errors.Add($"{at}: const"); break;
                case "pattern": if (value?.GetValueKind() == JsonValueKind.String && !Regex.IsMatch((string)value!, Ecma((string)arg!))) errors.Add($"{at}: pattern"); break;
                case "minimum": if (value?.GetValueKind() == JsonValueKind.Number && value.GetValue<double>() < (double)arg!) errors.Add($"{at}: below {arg}"); break;
                case "maximum": if (value?.GetValueKind() == JsonValueKind.Number && value.GetValue<double>() > (double)arg!) errors.Add($"{at}: above {arg}"); break;
                case "minProperties": if (value is JsonObject o1 && o1.Count < (int)arg!) errors.Add($"{at}: minProperties"); break;
                case "required":
                    if (value is JsonObject o2)
                        foreach (var name in arg!.AsArray())
                            if (!o2.ContainsKey((string)name!)) errors.Add($"{at}: required {name}");
                    break;
                case "properties":
                    if (value is JsonObject o3)
                        foreach (var (name, sub) in arg!.AsObject())
                            if (o3.TryGetPropertyValue(name, out var v)) Check(sub!, v, $"{at}/{name}", errors);
                    break;
                case "additionalProperties":
                    if (value is JsonObject o4)
                    {
                        var named = s["properties"]?.AsObject();
                        foreach (var (name, v) in o4)
                            if (named is null || !named.ContainsKey(name)) Check(arg!, v, $"{at}/{name}", errors);
                    }
                    break;
                case "propertyNames":
                    if (value is JsonObject o5)
                        foreach (var (name, _) in o5) Check(arg!, JsonValue.Create(name), $"{at}/{name} (name)", errors);
                    break;
                case "items":
                    if (value is JsonArray a3)
                        for (int i = 0; i < a3.Count; i++) Check(arg!, a3[i], $"{at}/{i}", errors);
                    break;
                case "allOf":
                    foreach (var sub in arg!.AsArray()) Check(sub!, value, at, errors);
                    break;
                case "not":
                    if (Errors(arg!, value).Count == 0) errors.Add($"{at}: not");
                    break;
                case "if":
                    var branch = Errors(arg!, value).Count == 0 ? s["then"] : s["else"];
                    if (branch is not null) Check(branch, value, at, errors);
                    break;
                default: throw new NotSupportedException($"The test's JSON Schema validator does not know the keyword '{keyword}'.");
            }
        }
    }

    private List<string> Errors(JsonNode schema, JsonNode? value)
    {
        var errors = new List<string>();
        Check(schema, value, "", errors);
        return errors;
    }

    /// <summary>
    /// The pattern with a final <c>$</c> as JSON Schema's (ECMA-262) means it, the end of the text: in .NET <c>$</c> also
    /// matches before a final line break, which would let "a\n" through a one-line pattern.
    /// </summary>
    private static string Ecma(string pattern) =>
        pattern.EndsWith('$') && !pattern.EndsWith(@"\$") ? pattern[..^1] + @"\z" : pattern;

    private JsonNode Ref(string reference)
    {
        const string prefix = "#/$defs/";
        if (!reference.StartsWith(prefix)) throw new NotSupportedException($"The test's JSON Schema validator reads only '{prefix}' references, not '{reference}'.");
        return root["$defs"]![reference[prefix.Length..]] ?? throw new KeyNotFoundException(reference);
    }

    private static string TypeOf(JsonNode? value) => value?.GetValueKind() switch
    {
        null or JsonValueKind.Null => "null",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Number => value.ToJsonString().Contains('.') ? "number" : "integer",
        _ => "unknown",
    };
}
