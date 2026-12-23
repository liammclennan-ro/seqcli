using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Seq.Api.Model;
using Seq.Api.Model.Signals;
using SeqCli.Templates.Export;
using Xunit;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable once CollectionNeverQueried.Global

namespace SeqCli.Tests.Templates;

class TestEntity : Entity
{
    public string Name { get; set; }
    public string ReferencedId { get; set; }
    public List<int> Numbers { get; set; }
    public List<string> Strings { get; set; }
    public Dictionary<string, string> Dictionary { get; set; }
}
    
class SignalExpressionEntity : Entity
{
    public SignalExpressionPart Expression { get; set; }
}

public class TemplateWriterTests
{
    [Fact]
    public async Task WritesTemplates()
    {
        var entity = new TestEntity
        {
            Id = "test-stuff",
            Name = "Test Stuff",
            ReferencedId = "test-ref",
            Numbers = [1, 2, 3],
            Strings = ["test"],
            Dictionary = new Dictionary<string, string>{ ["First"] = "a" }
        };

        const string referencedTemplateName = "Referenced";
            
        var tvm = new TemplateValueMap();
        tvm.AddReferencedTemplate(entity.ReferencedId, referencedTemplateName);
        tvm.MapAsReference<TestEntity>(nameof(TestEntity.ReferencedId));
        tvm.Ignore<TestEntity>(nameof(TestEntity.Strings));

        var content = new StringWriter();
        await TemplateWriter.WriteTemplateAsync(content, entity, tvm);

        var expected = (await File.ReadAllTextAsync("Templates/test-Expected.template")).Replace("\r\n", "\n");
        var actual = content.ToString().Replace("\r\n", "\n");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task ReferenceListsAreIndented()
    {
        var entity = new TestEntity { Strings = ["signal-1", "signal-2", "other"] };

        var tvm = new TemplateValueMap();
        tvm.AddReferencedTemplate("signal-1", "First");
        tvm.AddReferencedTemplate("signal-2", "Second");
        tvm.MapAsReferenceList<TestEntity>(nameof(TestEntity.Strings));

        Assert.Contains(
            "  \"Strings\": [\n    ref(\"First\"),\n    ref(\"Second\"),\n    \"other\"\n  ],\n",
            await WriteAsync(entity, tvm));
    }

    [Theory]
    [InlineData("caf\u00e9 <b> & 'q'", "caf\u00e9 <b> & 'q'")]
    [InlineData("\U0001F600!", "\U0001F600!")]
    [InlineData(@"\uD83D\uDE00", @"\\uD83D\\uDE00")]
    [InlineData("\\\U0001F600", "\\\\\U0001F600")]
    public async Task OnlyNecessaryCharactersAreEscaped(string name, string expected)
    {
        Assert.Contains($"\"Name\": \"{expected}\"", await WriteAsync(new TestEntity { Name = name }, new TemplateValueMap()));
    }

    [Fact]
    public async Task PropertiesIgnoredWhenNullAreOmitted()
    {
        var content = await WriteAsync(new SignalExpressionEntity { Expression = SignalExpressionPart.Signal("signal-1") }, new TemplateValueMap());

        Assert.Contains("\"SignalId\": \"signal-1\"", content);
        Assert.Contains("\"Kind\": \"Signal\"", content);
        Assert.DoesNotContain("\"Left\"", content);
    }

    static async Task<string> WriteAsync(Entity entity, TemplateValueMap tvm)
    {
        var content = new StringWriter();
        await TemplateWriter.WriteTemplateAsync(content, entity, tvm);
        return content.ToString().Replace("\r\n", "\n");
    }
}