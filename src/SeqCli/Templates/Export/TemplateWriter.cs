using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Seq.Api.Model;
using Seq.Api.Serialization;

namespace SeqCli.Templates.Export;

static partial class TemplateWriter
{
    public const string TemplateFileExtension = "template";

    static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = SerializationOptions.Options.Encoder,
        MaxDepth = SerializationOptions.Options.MaxDepth
    };

    public static async Task WriteTemplateAsync(TextWriter writer, Entity entity, TemplateValueMap templateValueMap)
    {
        using var buffer = new MemoryStream();
        await using (var jw = new Utf8JsonWriter(buffer, WriterOptions))
        {
            WriteObject(jw, entity, templateValueMap, annotateAsResource: true);
        }

        var template = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        await writer.WriteAsync(UnescapeSurrogatePairs(template));
    }

    // `Utf8JsonWriter` always escapes characters outside the basic multilingual plane, such as emoji. Templates are
    // edited and diffed by people, so these are written literally.
    static string UnescapeSurrogatePairs(string json)
        => EscapeSequence().Replace(json, m => m.Groups["hi"].Success
            ? new string([ParseHexChar(m.Groups["hi"]), ParseHexChar(m.Groups["lo"])])
            : m.Value);

    static char ParseHexChar(Group hex) => (char)ushort.Parse(hex.ValueSpan, NumberStyles.HexNumber);

    // The second alternative consumes all other escapes, so that the `u` in `\\uD83D` isn't mistaken for one.
    [GeneratedRegex(@"\\u(?<hi>[Dd][89ABab][0-9A-Fa-f]{2})\\u(?<lo>[Dd][C-Fc-f][0-9A-Fa-f]{2})|\\.")]
    private static partial Regex EscapeSequence();

    static void WriteValue(Utf8JsonWriter jw, object? v, TemplateValueMap templateValueMap, PropertyInfo? enclosingProperty = null)
    {
        switch (v)
        {
            case null:
                jw.WriteNullValue();
                break;
            case string s:
                jw.WriteStringValue(s);
                break;
            case IReadOnlyDictionary<string, string> ds:
                WriteDictionary(jw, ds, templateValueMap, enclosingProperty);
                break;
            case IReadOnlyDictionary<string, object?>:
                WriteUntyped(jw, v);
                break;
            case IEnumerable a:
                WriteArray(jw, a, templateValueMap, enclosingProperty);
                break;
            case not null when v.GetType().IsClass:
                WriteObject(jw, v, templateValueMap);
                break;
            default:
                WriteUntyped(jw, v);
                break;
        }
    }

    // Serializing as `object` applies the API client's handling of scalars and untyped values.
    static void WriteUntyped(Utf8JsonWriter jw, object v)
        => JsonSerializer.Serialize(jw, v, typeof(object), SerializationOptions.Options);

    // Template functions like `ref("name")` aren't valid JSON.
    static void WriteRaw(Utf8JsonWriter jw, string raw)
        => jw.WriteRawValue(raw, skipInputValidation: true);

    static void WriteArray(Utf8JsonWriter jw, IEnumerable a, TemplateValueMap templateValueMap, PropertyInfo? enclosingProperty = null)
    {
        jw.WriteStartArray();

        foreach (var v in a)
        {
            if (enclosingProperty != null &&
                templateValueMap.TryGetRawElement(enclosingProperty, v, out var raw))
            {
                // Raw array elements aren't indented by the writer.
                WriteRaw(jw, WriterOptions.NewLine + new string(' ', jw.CurrentDepth * WriterOptions.IndentSize) + raw);
            }
            else
            {
                WriteValue(jw, v, templateValueMap);
            }
        }

        jw.WriteEndArray();
    }

    static void WriteDictionary(Utf8JsonWriter jw, IReadOnlyDictionary<string, string> ds, TemplateValueMap templateValueMap, PropertyInfo? enclosingProperty = null)
    {
        jw.WriteStartObject();

        foreach (var (k, v) in ds)
        {
            jw.WritePropertyName(k);

            if (enclosingProperty != null &&
                templateValueMap.TryGetRawElement(enclosingProperty, v, out var raw))
            {
                WriteRaw(jw, raw);
            }
            else
            {
                WriteValue(jw, v, templateValueMap);
            }
        }

        jw.WriteEndObject();
    }

    static void WriteObject(Utf8JsonWriter jw, object o, TemplateValueMap templateValueMap, bool annotateAsResource = false)
    {
        jw.WriteStartObject();

        if (annotateAsResource)
            jw.WriteString("$entity", EntityName.FromEntityType(o.GetType()));

        foreach (var (pi, v) in GetTemplateProperties(o))
        {
            if (templateValueMap.IsIgnored(pi))
                continue;

            var isIgnoredWhenNull = pi.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition
                is JsonIgnoreCondition.WhenWritingNull or JsonIgnoreCondition.WhenWritingDefault;
            if (isIgnoredWhenNull && v == null || v is 0 or 0m or 0u)
                continue;

            jw.WritePropertyName(pi.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? pi.Name);

            if (templateValueMap.TryGetRawValue(pi, v, out var raw))
                WriteRaw(jw, raw);
            else
                WriteValue(jw, v, templateValueMap, pi);
        }

        jw.WriteEndObject();
    }

    static IEnumerable<(PropertyInfo, object?)> GetTemplateProperties(object o)
    {
        return o.GetType()
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.GetProperty)
            .Where(pi => pi.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always } &&
                         pi.GetCustomAttribute<ObsoleteAttribute>() == null)
            .Where(pi => pi.PropertyType != typeof(LinkCollection) && pi.Name != "Id")
            .Select(pi => (pi, pi.GetValue(o)));
    }
}
