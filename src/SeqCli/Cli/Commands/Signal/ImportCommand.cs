// Copyright © Datalust and contributors.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Seq.Api.Model.Signals;
using Seq.Api.Serialization;
using SeqCli.Api;
using SeqCli.Cli.Features;
using SeqCli.Config;

namespace SeqCli.Cli.Commands.Signal;

[Command("signal", "import", "Import signals in newline-delimited JSON format",
    Example="seqcli signal import -i ./Exceptions.json")]
class ImportCommand : Command
{
    readonly FileInputFeature _fileInputFeature;
    readonly EntityOwnerFeature _entityOwner;
    readonly ConnectionFeature _connection;
    readonly StoragePathFeature _storagePath;
    
    bool _merge;

    public ImportCommand()
    {
        Options.Add(
            "merge",
            "Update signals that have ids matching those in the imported data; the default is to always create new signals",
            _ => _merge = true);

        _fileInputFeature = Enable(new FileInputFeature("File to import"));
        _entityOwner = Enable(new EntityOwnerFeature("signal", "import", "imported"));
        _connection = Enable<ConnectionFeature>();
        _storagePath = Enable<StoragePathFeature>();
    }

    protected override async Task<int> Run()
    {
        var config = RuntimeConfigurationLoader.Load(_storagePath);
        var connection = SeqConnectionFactory.Connect(_connection, config);

        using var input = _fileInputFeature.OpenSingleInput();
        while (await input.ReadLineAsync() is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                // Explicitly copying fields here ensures we don't try copying links or ids; for other
                // entity types it'll ensure we notice places that "referential integrity" has to be
                // maintained.
                var src = ReadSignal(line);
                if (src == null) continue;

                SignalEntity dest;
                if (_merge && src.Id != null)
                {
                    try
                    {
                        dest = await connection.Signals.FindAsync(src.Id);
                    }
                    catch (Exception)
                    {
                        dest = await connection.Signals.TemplateAsync();
                    }
                }
                else
                {
                    dest = await connection.Signals.TemplateAsync();
                }
                    
                dest.Title = src.Title;
                dest.Description = src.Description;
                dest.ExplicitGroupName = src.ExplicitGroupName;
                dest.Grouping = src.Grouping;
                dest.IsProtected = src.IsProtected;
                dest.Filters = src.Filters;
                dest.Columns = src.Columns;
                dest.OwnerId = _entityOwner.OwnerId;

                if (_merge && dest.Id != null)
                {
                    await connection.Signals.UpdateAsync(dest);
                }
                else
                {
                    await connection.Signals.AddAsync(dest);
                }
            }
        }

        return 0;
    }

    // As the API client reads signals, except that enum values may also be numbers.
    static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(SerializationOptions.Options);
        var enums = options.Converters.IndexOf(options.Converters.OfType<JsonStringEnumConverter>().Single());
        options.Converters[enums] = new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: true);
        return options;
    }

    internal static SignalEntity? ReadSignal(string json)
        => JsonSerializer.Deserialize<SignalEntity>(json, SerializerOptions);
}