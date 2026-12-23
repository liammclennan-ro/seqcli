#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using Seq.Api.Model.Signals;
using SeqCli.Cli.Commands.Signal;
using SeqCli.Output;
using Xunit;

namespace SeqCli.Tests.Signals;

public class SignalImportTests
{
    [Fact]
    public void ExportedSignalsAreRead()
    {
        // The format written by `seqcli signal list --json` prior to the adoption of `System.Text.Json`.
        const string line =
            """{"Title":"Errors","Description":null,"Filters":[{"Description":null,"DescriptionIsExcluded":false,"Filter":"@Level = 'Error'","FilterNonStrict":null}],"Columns":[{"Expression":"Customer"}],"IsProtected":true,"IsIndexSuppressed":false,"Grouping":"Explicit","ExplicitGroupName":"Levels","OwnerId":null,"Id":"signal-1"}""";

        AssertIsExpected(ImportCommand.ReadSignal(line));
    }

    [Fact]
    public void SignalsRoundTripThroughJsonOutput()
    {
        var signal = new SignalEntity
        {
            Id = "signal-1",
            Title = "Errors",
            Filters = [new() { Filter = "@Level = 'Error'" }],
            Columns = [new() { Expression = "Customer" }],
            IsProtected = true,
            Grouping = SignalGrouping.Explicit,
            ExplicitGroupName = "Levels"
        };

        AssertIsExpected(ImportCommand.ReadSignal(OutputFormat.EntityToJson(signal).ToJsonString()));
    }

    [Fact]
    public async Task NullLinesAreSkipped()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "null\n\nnull\n");

            // No server is contacted, because there are no signals to import.
            var import = Task.Run(() => new ImportCommand().Invoke(["-i", path, "--storage", Path.GetTempPath()]));
            Assert.Equal(0, await import.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    static void AssertIsExpected(SignalEntity? signal)
    {
        Assert.NotNull(signal);
        Assert.Equal("signal-1", signal.Id);
        Assert.Equal("Errors", signal.Title);
        Assert.Equal("@Level = 'Error'", Assert.Single(signal.Filters).Filter);
        Assert.Equal("Customer", Assert.Single(signal.Columns).Expression);
        Assert.True(signal.IsProtected);
        Assert.Equal(SignalGrouping.Explicit, signal.Grouping);
        Assert.Equal("Levels", signal.ExplicitGroupName);
    }
}
