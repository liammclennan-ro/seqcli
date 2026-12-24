using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Seq.Api.Model.Data;
using Seq.Api.Serialization;
using SeqCli.Config;
using SeqCli.Output;
using Xunit;

namespace SeqCli.Tests.Output;

// `OutputFormat` writes to `Console.Out`, which these tests replace while they run.
[CollectionDefinition(Name, DisableParallelization = true)]
public class ConsoleOutputCollection
{
    public const string Name = "Console output";
}

[Collection(ConsoleOutputCollection.Name)]
public class OutputFormatStructuredValueTests
{
    public static TheoryData<string> StructuredValues => new()
    {
        """{"a":1,"b":{"c":"text"}}""",
        """[1,"two",[3]]""",
        "{}",
        "[]",
    };

    [Theory]
    [MemberData(nameof(StructuredValues))]
    public void StructuredQueryResultCellsAreWrittenToCsvAsJson(string cellJson)
    {
        // Read the result the way the API client does, so the cell has whatever type the client gives it.
        var result = JsonSerializer.Deserialize<QueryResultPart>(
            $$"""{"Columns":["Value"],"Rows":[[{{cellJson}}]]}""",
            SerializationOptions.Options)!;

        var output = Capture(format => format.WriteQueryResult(result));

        var lines = output.Split(Environment.NewLine, 2);
        Assert.Equal(2, lines.Length);
        Assert.Equal("\"Value\"", lines[0]);

        var cell = lines[1].TrimEnd('\r', '\n');
        Assert.StartsWith("\"", cell);
        Assert.EndsWith("\"", cell);

        AssertIsJson(cellJson, cell[1..^1].Replace("\"\"", "\""));
    }

    [Theory]
    [MemberData(nameof(StructuredValues))]
    public void StructuredObjectsAreWrittenToTextAsJson(string valueJson)
    {
        var value = JsonSerializer.Deserialize<object>(valueJson, SerializationOptions.Options)!;

        var output = Capture(format => format.WriteObject(value));

        AssertIsJson(valueJson, output);
    }

    static void AssertIsJson(string expectedJson, string actual)
    {
        // What `object.ToString()` gives for the collections that the client reads objects and arrays as.
        Assert.DoesNotContain("System.Collections", actual);

        // Indentation is up to the formatter; the value isn't.
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expectedJson), JsonNode.Parse(actual)),
            $"Expected JSON equivalent to `{expectedJson}`, but got `{actual}`.");
    }

    static string Capture(Action<OutputFormat> write)
    {
        var format = new OutputFormat(
            OutputSyntax.Text,
            noColor: true,
            forceColor: null,
            new SeqCliOutputConfig(),
            plainTextTemplate: null,
            noColorSetInEnvironment: false,
            outputIsRedirected: true,
            allowAnsiEscapes: false);

        var original = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            write(format);
        }
        finally
        {
            Console.SetOut(original);
        }

        return captured.ToString();
    }
}
