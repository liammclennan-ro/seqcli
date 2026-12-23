#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json.Linq;
using Seq.Api.Model.Data;
using Seq.Api.Model.Signals;
using SeqCli.Output;
using Xunit;

namespace SeqCli.Tests.Output;

public class OutputFormatJsonTests
{
    [Fact]
    public void EntitiesAreConvertedUsingApiConventions()
    {
        var json = OutputFormat.EntityToJson(new SignalEntity
        {
            Id = "signal-1",
            Title = "Errors",
            Grouping = SignalGrouping.Explicit
        });

        Assert.Equal("signal-1", (string?)json["Id"]);
        Assert.Equal("Errors", (string?)json["Title"]);
        Assert.Equal("Explicit", (string?)json["Grouping"]);
        Assert.False(json.ContainsKey("Links"));
        Assert.False(json.ContainsKey("ExtensionData"));
        Assert.False(json.ContainsKey("IsRestricted"));

        // Nulls are only omitted when the API model says so.
        Assert.True(json.ContainsKey("Description"));
        Assert.Null(json["Description"]);
    }

    [Fact]
    public void UnusedQueryResultMembersAreOmitted()
    {
        var json = OutputFormat.ObjectToJson(new QueryResultPart { Columns = ["n"], Rows = [[1L], [null]] })!.AsObject();

        Assert.Equal("""[[1],[null]]""", json["Rows"]!.ToJsonString());
        Assert.False(json.ContainsKey("Error"));
        Assert.False(json.ContainsKey("Series"));
    }

    [Theory]
    [MemberData(nameof(UntypedValueCases))]
    public void UntypedValuesAreConverted(object value, string expected)
    {
        Assert.Equal(expected, OutputFormat.ObjectToJson(value)!.ToJsonString());
    }

    public static IEnumerable<object[]> UntypedValueCases() =>
    [
        [JObject.Parse("""{"a":[1,null]}"""), """{"a":[1,null]}"""],
        [new { Response = "ok" }, """{"Response":"ok"}"""],
        [new List<object?> { "a", 1L, 1.5m, null }, """["a",1,1.5,null]"""],
        [
            new Dictionary<string, object?> { ["n"] = BigInteger.Parse("123456789012345678901234567890") },
            """{"n":123456789012345678901234567890}"""
        ]
    ];
}
