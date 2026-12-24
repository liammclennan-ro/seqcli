using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using SeqCli.Cli.Commands.Settings;
using SeqCli.Tests.Output;
using Xunit;

namespace SeqCli.Tests.Commands;

// The command writes to `Console.Out`, which these tests replace while they run.
[Collection(ConsoleOutputCollection.Name)]
public class SettingShowCommandTests
{
    [Theory]
    [InlineData("""{"theme":"dark","rowLimit":100,"pinned":["a","b"]}""")]
    [InlineData("""["a",1,{"b":null}]""")]
    [InlineData("{}")]
    public async Task StructuredSettingValuesArePrintedAsJson(string valueJson)
    {
        var output = await ShowAsync(valueJson);

        // What `object.ToString()` gives for the collections that the client reads objects and arrays as.
        Assert.DoesNotContain("System.Collections", output);

        // Indentation is up to the command; the value isn't.
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(valueJson), JsonNode.Parse(output)),
            $"Expected JSON equivalent to `{valueJson}`, but got `{output}`.");
    }

    [Theory]
    [InlineData("\"text\"", "text")]
    [InlineData("42", "42")]
    [InlineData("1.5", "1.5")]
    public async Task ScalarSettingValuesArePrintedAsText(string valueJson, string expected)
    {
        Assert.Equal(expected, await ShowAsync(valueJson));
    }

    // Runs `seqcli setting show -n NewUserPreferences` against a server that gives the setting this value.
    static async Task<string> ShowAsync(string valueJson)
    {
        using var server = new StubSeqServer(new Dictionary<string, string>
        {
            ["/api"] =
                """{"Links":{"SettingsResources":"api/settings/resources"}}""",
            ["/api/settings/resources"] =
                """{"Links":{"NewUserPreferences":"api/settings/setting-newuserpreferences"}}""",
            ["/api/settings/setting-newuserpreferences"] =
                // The space keeps the closing brace apart from the interpolation's own.
                $$"""{"Id":"setting-newuserpreferences","Name":"newuserpreferences","Links":{},"Value":{{valueJson}} }""",
        });

        // An empty folder, so that the command doesn't pick up the configuration of whoever runs the test.
        var storage = Directory.CreateTempSubdirectory("seqcli-tests-");

        var original = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            var exitCode = await new ShowCommand().Invoke(
            [
                "--name=NewUserPreferences",
                $"--server={server.Url}",
                $"--storage={storage.FullName}"
            ]);

            Assert.Equal(0, exitCode);
        }
        finally
        {
            Console.SetOut(original);
            storage.Delete(recursive: true);
        }

        return captured.ToString();
    }

    /// <summary>
    /// Answers <c>GET</c> requests on a loopback port with fixed JSON documents, by path. Anything else is a 404.
    /// </summary>
    sealed class StubSeqServer : IDisposable
    {
        readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        readonly IReadOnlyDictionary<string, string> _documents;

        public StubSeqServer(IReadOnlyDictionary<string, string> documents)
        {
            _documents = documents;
            _listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _ = Task.Run(ServeAsync);
        }

        public string Url { get; }

        async Task ServeAsync()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync();
                }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
                {
                    // The listener has been stopped.
                    return;
                }

                using (client)
                {
                    try
                    {
                        await RespondAsync(client.GetStream());
                    }
                    catch (IOException)
                    {
                        // The client went away; the test will report whatever it was waiting for.
                    }
                }
            }
        }

        async Task RespondAsync(NetworkStream stream)
        {
            using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);

            // `GET /path HTTP/1.1`, then headers up to a blank line. These requests have no body.
            var requestLine = await reader.ReadLineAsync();
            if (requestLine == null)
                return;

            while (await reader.ReadLineAsync() is { Length: > 0 })
            {
            }

            var parts = requestLine.Split(' ');
            var path = parts.Length > 1 ? parts[1].Split('?')[0] : "";

            var found = _documents.TryGetValue(path, out var document);
            var body = Encoding.UTF8.GetBytes(found ? document! : """{"Error":"Not found."}""");
            var head = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {(found ? "200 OK" : "404 Not Found")}\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                $"Content-Length: {body.Length}\r\n" +
                "Connection: close\r\n" +
                "\r\n");

            await stream.WriteAsync(head);
            await stream.WriteAsync(body);
            await stream.FlushAsync();
        }

        public void Dispose()
        {
            _listener.Stop();
        }
    }
}
