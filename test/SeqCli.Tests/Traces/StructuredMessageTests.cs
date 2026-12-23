#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using SeqCli.Traces;
using Xunit;

namespace SeqCli.Tests.Traces;

public class StructuredMessageTests
{
    static JObject Hole(string name, string? raw = null, object? value = null)
    {
        var hole = new JObject(new JProperty("name", name), new JProperty("raw", raw ?? $"{{{name}}}"));
        if (value != null)
            hole.Add("value", JToken.FromObject(value));
        return hole;
    }

    [Fact]
    public void MissingStructuredMessagesReadAsEmpty()
    {
        foreach (var cell in new object?[] { null, JValue.CreateNull() })
        {
            var (mt, properties) = StructuredMessage.Read(cell);
            Assert.Equal("", mt);
            Assert.Empty(properties);
        }
    }

    [Fact]
    public void TextTokensAreRead()
    {
        var (mt, properties) = StructuredMessage.Read(new JArray("Hello", ", ", "world"));

        Assert.Equal("Hello, world", mt);
        Assert.Empty(properties);
    }

    [Fact]
    public void LiteralBracesAreEscapedInTemplateText()
    {
        var (mt, _) = StructuredMessage.Read(new JArray("a {not-a-hole} b"));
        Assert.Equal("a {{not-a-hole}} b", mt);
    }

    [Fact]
    public void HolesCarryRawTextAndValues()
    {
        var (mt, properties) = StructuredMessage.Read(new JArray(
            "Hello, ", Hole("Name", "{Name:x}", "World"), "!"));

        Assert.Equal("Hello, {Name:x}!", mt);

        var property = Assert.Single(properties);
        Assert.Equal("Name", property.Key);
        Assert.Equal("World", (string?)property.Value);
    }

    [Fact]
    public void HolesWithoutValuesContributeNoProperties()
    {
        var (mt, properties) = StructuredMessage.Read(new JArray(Hole("Name")));

        Assert.Equal("{Name}", mt);
        Assert.Empty(properties);
    }

    [Fact]
    public void DuplicateHolesContributeASingleProperty()
    {
        var (_, properties) = StructuredMessage.Read(new JArray(
            Hole("Name", value: "World"), " and ", Hole("Name", value: "World")));

        Assert.Single(properties);
    }

    [Fact]
    public void ScalarHoleValuesAreRead()
    {
        var (_, properties) = StructuredMessage.Read(new JArray(Hole("Count", value: 42L)));

        Assert.Equal(42L, (long?)Assert.Single(properties).Value);
    }

    [Fact]
    public void StructuredHoleValuesBecomeObjects()
    {
        var (_, properties) = StructuredMessage.Read(new JArray(
            Hole("Order", value: new JObject(new JProperty("Id", 7)))));

        var structure = Assert.IsType<JsonObject>(Assert.Single(properties).Value);
        Assert.Equal(7, (int?)structure["Id"]);
    }

    [Fact]
    public void DottedHoleNamesBecomeNestedObjects()
    {
        var (mt, properties) = StructuredMessage.Read(new JArray(
            Hole("user.name", value: "Barney")));

        Assert.Equal("{user.name}", mt);
        var user = Assert.IsType<JsonObject>(properties["user"]);
        Assert.Equal("Barney", (string?)user["name"]);
    }

    [Fact]
    public void TrailingWhitespaceIsTrimmed()
    {
        var (mt, _) = StructuredMessage.Read(new JArray("Hi ", "}", " \n"));

        Assert.Equal("Hi }}", mt);
    }

    [Fact]
    public void WhitespaceOnlyMessagesReadAsEmpty()
    {
        var (mt, _) = StructuredMessage.Read(new JArray("   "));

        Assert.Equal("", mt);
    }

    [Fact]
    public void TrailingHolesAreNotTrimmed()
    {
        var (mt, _) = StructuredMessage.Read(new JArray("Took ", Hole("Elapsed")));
        Assert.Equal("Took {Elapsed}", mt);
    }

    [Fact]
    public void PlainCollectionsAreRead()
    {
        var (mt, properties) = StructuredMessage.Read(new List<object?>
        {
            "Hello, {",
            new Dictionary<string, object?> { ["name"] = "user.name", ["raw"] = "{user.name:x}", ["value"] = "Barney" },
            new Dictionary<string, object?>
            {
                ["name"] = "Order",
                ["value"] = new Dictionary<string, object?> { ["Id"] = 7L, ["Tags"] = new List<object?> { "a", null } }
            },
            new Dictionary<string, object?> { ["name"] = "Nothing", ["value"] = null },
            new Dictionary<string, object?> { ["name"] = "Missing" },
            " \n"
        });

        Assert.Equal("Hello, {{{user.name:x}{Order}{Nothing}{Missing}", mt);
        Assert.Equal(
            """{"user":{"name":"Barney"},"Order":{"Id":7,"Tags":["a",null]},"Nothing":null}""",
            properties.ToJsonString());
    }

    [Fact]
    public void UnexpectedPlainCellsAndTokensAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read(new Dictionary<string, object?>()));
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read(new List<object?> { 42L }));
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read(new List<object?> { null }));
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read(new List<object?> { new Dictionary<string, object?>() }));
    }

    [Fact]
    public void UnexpectedCellsAndTokensAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read("just text"));
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read(new JArray(42)));
        Assert.Throws<InvalidDataException>(() => StructuredMessage.Read(new JArray(new JObject())));
    }
}
