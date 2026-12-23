#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json.Linq;
using Seq.Api.Model.Shared;
using SeqCli.Api;
using SeqCli.Tests.Support;
using Xunit;

namespace SeqCli.Tests.Api;

public class ToSystemTextJsonTests
{
    [Theory]
    [MemberData(nameof(ApiValueCases))]
    public void ApiValuesAreConverted(object? value, string expectedJson)
    {
        Assert.Equal(expectedJson, ToSystemTextJson.FromApiValue(value)?.ToJsonString() ?? "null");
    }

    public static IEnumerable<object?[]> ApiValueCases() =>
    [
        [null, "null"],
        ["test", "\"test\""],
        [true, "true"],
        [42L, "42"],
        [1.5m, "1.5"],
        [BigInteger.Parse("123456789012345678901234567890"), "123456789012345678901234567890"],
        [new Dictionary<string, object?>(), "{}"],
        [new List<object?>(), "[]"],
        [
            new Dictionary<string, object?> { ["Name"] = "Ana", ["Address"] = new Dictionary<string, object?> { ["Zip"] = 4000L } },
            """{"Name":"Ana","Address":{"Zip":4000}}"""
        ],
        [new List<object?> { 1L, "two", null, false }, """[1,"two",null,false]"""],
        [
            new List<object?> { new Dictionary<string, object?> { ["Id"] = 1L, ["Tags"] = new List<object?> { "a" }, ["Note"] = null } },
            """[{"Id":1,"Tags":["a"],"Note":null}]"""
        ],
        [
            new Dictionary<string, object?> { ["Big"] = BigInteger.Parse("123456789012345678901234567890") },
            """{"Big":123456789012345678901234567890}"""
        ],
        [JObject.Parse("""{"Name":"Ana","Tags":["a",1]}"""), """{"Name":"Ana","Tags":["a",1]}"""]
    ];

    [Fact]
    public void NestedEventPropertiesAndAttributesAreConverted()
    {
        static EventPropertyPart Nested(string name) =>
            new(name, new Dictionary<string, object?> { ["Name"] = "Ana" });

        var evt = Some.MakeEvent(e =>
        {
            e.Properties = [Nested("User")];
            e.Resource = [Nested("service")];
            e.Scope = [Nested("library")];
        });

        var json = EventEntityJson.ToEventJson(evt);

        Assert.Equal("""{"Name":"Ana"}""", json["User"]!.ToJsonString());
        Assert.Equal("""{"service":{"Name":"Ana"}}""", json["@ra"]!.ToJsonString());
        Assert.Equal("""{"library":{"Name":"Ana"}}""", json["@sa"]!.ToJsonString());
    }
}
