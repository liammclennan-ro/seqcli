#nullable enable
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using SeqCli.Mcp.Schema;
using SeqCli.Tests.Support;
using Xunit;

namespace SeqCli.Tests.Mcp.Schema;

public class EventEntitySchemaTests
{
    [Theory]
    [MemberData(nameof(NestedValues))]
    public void NestedPropertyPathsAreEnumerated(object value)
    {
        var evt = Some.MakeEvent(e =>
        {
            e.Properties = Some.MakeProperties(("http", value));
            e.Resource = Some.MakeProperties(("http", value));
        });

        Assert.Equal(
            [
                "http", "http.request", "http.request.method", "http['content-type']",
                "@Resource.http", "@Resource.http.request", "@Resource.http.request.method", "@Resource.http['content-type']"
            ],
            EventEntitySchema.EnumeratePropertyAccessorPaths(evt));
    }

    public static IEnumerable<object[]> NestedValues() =>
    [
        [JObject.Parse("""{"request":{"method":"GET"},"content-type":"json"}""")],
        [
            new Dictionary<string, object?>
            {
                ["request"] = new Dictionary<string, object?> { ["method"] = "GET" },
                ["content-type"] = "json"
            }
        ]
    ];

    [Fact]
    public void PathDepthIsLimited()
    {
        object? value = null;
        for (var i = 0; i < 10; ++i)
            value = new Dictionary<string, object?> { ["a"] = value };

        var evt = Some.MakeEvent(e => e.Properties = Some.MakeProperties(("a", value)));

        Assert.Equal("a.a.a.a.a", EventEntitySchema.EnumeratePropertyAccessorPaths(evt).Last());
    }
}
