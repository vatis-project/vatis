using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Vatsim.Vatis.Config;
using Vatsim.Vatis.Io;
using Vatsim.Vatis.Profiles;
using Vatsim.Vatis.Profiles.AtisFormat.Nodes;
using Vatsim.Vatis.Profiles.Models;
using Xunit;

namespace Vatsim.Vatis.Tests.Profiles;

[Collection("AppData")]
public sealed class ProfileRepositoryTests : IDisposable
{
    private const string UpdateUrl = "https://profiles.example.com/profile.json";
    private readonly string _appDataPath = Path.Combine(Path.GetTempPath(), "vatis-tests-" + Guid.NewGuid());

    public ProfileRepositoryTests()
    {
        PathProvider.SetAppDataPath(_appDataPath);
    }

    public void Dispose()
    {
        PathProvider.SetAppDataPath(string.Empty);
        if (Directory.Exists(_appDataPath))
        {
            Directory.Delete(_appDataPath, recursive: true);
        }
    }

    [Fact]
    public async Task Update_AfterUserRename_PreservesLocalName()
    {
        var (repository, downloader) = Create();
        var profile = SaveLocalProfile(repository, "Original Name");
        await repository.Rename(profile.Id, "01 - My Name");
        downloader.RemoteProfile = CreateRemoteProfile("Remote Name", updateSerial: 2);

        await repository.CheckForProfileUpdates();

        var updated = await repository.LoadById(profile.Id);
        Assert.NotNull(updated);
        Assert.Equal("01 - My Name", updated.Name);
        Assert.True(updated.IsNameOverridden);
        Assert.Equal(2, updated.UpdateSerial);
    }

    [Fact]
    public async Task Update_WithoutUserRename_UsesRemoteName()
    {
        var (repository, downloader) = Create();
        var profile = SaveLocalProfile(repository, "Original Name");
        downloader.RemoteProfile = CreateRemoteProfile("Remote Name", updateSerial: 2);

        await repository.CheckForProfileUpdates();

        var updated = await repository.LoadById(profile.Id);
        Assert.NotNull(updated);
        Assert.Equal("Remote Name", updated.Name);
        Assert.False(updated.IsNameOverridden);
        Assert.Equal(2, updated.UpdateSerial);
    }

    [Fact]
    public async Task Update_AfterUserRename_PreservesNameAcrossMultipleUpdates()
    {
        var (repository, downloader) = Create();
        var profile = SaveLocalProfile(repository, "Original Name");
        await repository.Rename(profile.Id, "01 - My Name");

        downloader.RemoteProfile = CreateRemoteProfile("Remote Name", updateSerial: 2);
        await repository.CheckForProfileUpdates();
        downloader.RemoteProfile = CreateRemoteProfile("Remote Name v3", updateSerial: 3);
        await repository.CheckForProfileUpdates();

        var updated = await repository.LoadById(profile.Id);
        Assert.NotNull(updated);
        Assert.Equal("01 - My Name", updated.Name);
        Assert.Equal(3, updated.UpdateSerial);
    }

    [Fact]
    public async Task Update_AfterImportWithIdOfOlderCopy_RestoresRemoteVersion()
    {
        var (repository, downloader) = Create();
        var local = SaveLocalProfile(repository, "Local Name");
        local.UpdateSerial = 3;
        repository.Save(local);
        var shipped = new Profile { Id = local.Id, Name = "Shipped Name", UpdateUrl = UpdateUrl, UpdateSerial = 1 };
        var path = Path.Combine(_appDataPath, "shipped.json");
        await File.WriteAllTextAsync(path,
            JsonSerializer.Serialize(shipped, SourceGenerationContext.NewDefault.Profile));
        await repository.ImportWithId(path);
        downloader.RemoteProfile = CreateRemoteProfile("Remote Name", updateSerial: 3);

        await repository.CheckForProfileUpdates();

        var updated = await repository.LoadById(local.Id);
        Assert.NotNull(updated);
        Assert.Equal("Remote Name", updated.Name);
        Assert.Equal(3, updated.UpdateSerial);
    }

    [Fact]
    public async Task Rename_SetsNameOverrideFlag()
    {
        var (repository, _) = Create();
        var profile = SaveLocalProfile(repository, "Original Name");

        await repository.Rename(profile.Id, "Renamed");

        var renamed = await repository.LoadById(profile.Id);
        Assert.NotNull(renamed);
        Assert.Equal("Renamed", renamed.Name);
        Assert.True(renamed.IsNameOverridden);
    }

    [Fact]
    public async Task Update_PreservesLocalVoicePackSettings()
    {
        var (repository, downloader) = Create();
        var profile = SaveLocalProfile(repository, "Original Name");
        var local = new AtisStation { Identifier = "EGLL", Name = "Heathrow", AtisType = AtisType.Combined };
        local.AtisVoice.UseTextToSpeech = false;
        local.AtisVoice.UseWavPack = true;
        local.AtisVoice.WavPackId = "pack-1";
        var localTts = new AtisStation { Identifier = "EGKK", Name = "Gatwick", AtisType = AtisType.Combined };
        profile.Stations!.AddRange([local, localTts]);
        repository.Save(profile);

        var remote = CreateRemoteProfile("Remote Name", updateSerial: 2);
        remote.Stations!.Add(new AtisStation { Identifier = "EGLL", Name = "Heathrow", AtisType = AtisType.Combined });
        remote.Stations.Add(new AtisStation { Identifier = "EGKK", Name = "Gatwick", AtisType = AtisType.Combined });
        downloader.RemoteProfile = remote;

        await repository.CheckForProfileUpdates();

        var updated = await repository.LoadById(profile.Id);
        Assert.NotNull(updated);
        var egll = updated.Stations!.Single(x => x.Identifier == "EGLL").AtisVoice;
        Assert.True(egll.UseWavPack);
        Assert.False(egll.UseTextToSpeech);
        Assert.Equal("pack-1", egll.WavPackId);
        var egkk = updated.Stations!.Single(x => x.Identifier == "EGKK").AtisVoice;
        Assert.False(egkk.UseWavPack);
        Assert.True(egkk.UseTextToSpeech);
    }

    private static Profile CreateRemoteProfile(string name, int updateSerial) => new()
    {
        Name = name,
        UpdateUrl = UpdateUrl,
        UpdateSerial = updateSerial,
    };

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "KEEP")]
    public async Task Save_DatisPreset_PersistsTextOnlyWhenAutoFetchDisabled(bool autoFetchDatis, string? expected)
    {
        var repository = new ProfileRepository(new FakeDownloader(), new AppConfig { AutoFetchDatis = autoFetchDatis });
        var datis = new AtisPreset { Name = "D-ATIS", AirportConditions = "KEEP", Notams = "KEEP" };
        var other = new AtisPreset { Name = "Normal", AirportConditions = "KEEP", Notams = "KEEP" };
        var profile = new Profile
        {
            Name = "Datis",
            Stations = [new AtisStation { Identifier = "KMIA", Name = "KMIA", Presets = [datis, other] }],
        };

        repository.Save(profile);

        // In-memory values are untouched.
        Assert.Equal("KEEP", datis.AirportConditions);
        Assert.Equal("KEEP", datis.Notams);

        var loaded = await repository.LoadById(profile.Id);
        Assert.NotNull(loaded);
        var presets = loaded.Stations![0].Presets;
        Assert.Equal(expected, presets.Single(x => x.Name == "D-ATIS").AirportConditions);
        Assert.Equal(expected, presets.Single(x => x.Name == "D-ATIS").Notams);
        Assert.Equal("KEEP", presets.Single(x => x.Name == "Normal").AirportConditions);
    }

    [Fact]
    public async Task Save_StationWithoutAtisFormat_DoesNotAddDefaults()
    {
        var (repository, _) = Create();
        var profile = await LoadWritten(repository, string.Empty);

        repository.Save(profile);

        Assert.Null(ReadFormat(profile.Id));
    }

    [Fact]
    public async Task Save_ChangedWeatherType_WritesOnlyThatEntry()
    {
        var (repository, _) = Create();
        var profile = await LoadWritten(repository, string.Empty);
        var types = profile.Stations![0].AtisFormat.PresentWeather.PresentWeatherTypes;
        types["RA"] = new PresentWeather.WeatherDescriptorType("RA", "Wet");

        repository.Save(profile);

        var format = ReadFormat(profile.Id)!;
        Assert.Equal("""{"presentWeather":{"presentWeatherTypes":{"RA":{"text":"RA","spoken":"Wet"}}}}""",
            format.ToJsonString());

        var loaded = await repository.LoadById(profile.Id);
        var loadedTypes = loaded!.Stations![0].AtisFormat.PresentWeather.PresentWeatherTypes;
        Assert.Equal("Wet", loadedTypes["RA"].Spoken);
        Assert.Equal(types.Count, loadedTypes.Count);
    }

    [Fact]
    public async Task Save_ChangedNestedSettings_LoadsTheSameFormat()
    {
        var (repository, _) = Create();
        var profile = await LoadWritten(repository, string.Empty);
        var format = profile.Stations![0].AtisFormat;
        format.SurfaceWind.SpeakLeadingZero = true;
        format.SurfaceWind.Standard.Template.Text = "{wind}";
        format.Visibility.FractionVoice["1/2SM"] = "half";
        format.Clouds.Types["FEW"] = new CloudType("FEW{altitude}", "a few at {altitude}");
        var expected = JsonSerializer.Serialize(format, SourceGenerationContext.NewDefault.AtisFormat);

        repository.Save(profile);

        var loaded = await repository.LoadById(profile.Id);
        Assert.Equal(expected, JsonSerializer.Serialize(loaded!.Stations![0].AtisFormat,
            SourceGenerationContext.NewDefault.AtisFormat));
        Assert.Null(ReadFormat(profile.Id)!["temperature"]);
    }

    [Fact]
    public async Task Save_DefaultsListedInFile_AreKept()
    {
        var (repository, _) = Create();
        const string format = """{"surfaceWind":{"speakLeadingZero":false},"presentWeather":{"presentWeatherTypes":{"RA":{"text":"RA","spoken":"rain"}}}}""";
        var profile = await LoadWritten(repository, $", \"atisFormat\": {format}");

        repository.Save(profile);

        Assert.Equal(format, ReadFormat(profile.Id)!.ToJsonString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Import_StationWithoutAtisFormat_DoesNotAddDefaults(bool keepId)
    {
        var (repository, _) = Create();
        var path = Path.Combine(_appDataPath, "import.json");
        await File.WriteAllTextAsync(path, MinimalProfile(Guid.NewGuid().ToString(), string.Empty));

        var profile = keepId ? await repository.ImportWithId(path) : await repository.Import(path);

        Assert.Null(ReadFormat(profile.Id));
    }

    [Fact]
    public async Task Export_RemovesDefaultsListedInSavedProfile()
    {
        var (repository, _) = Create();
        const string format = """{"surfaceWind":{"speakLeadingZero":true,"speakWindSpeedGroupFormat":false},"presentWeather":{"presentWeatherTypes":{"RA":{"text":"RA","spoken":"Rain"}}}}""";
        var profile = await LoadWritten(repository, $", \"atisFormat\": {format}");
        var path = Path.Combine(_appDataPath, "export.json");

        repository.Export(profile, path);

        var exported = JsonNode.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal("""{"surfaceWind":{"speakLeadingZero":true}}""",
            exported!["stations"]![0]!["atisFormat"]!.ToJsonString());
        Assert.Equal(format, ReadFormat(profile.Id)!.ToJsonString());
    }

    [Fact]
    public async Task Save_MinimalStationWithPreset_AddsOnlyIds()
    {
        var (repository, _) = Create();
        var profile = await LoadWritten(repository, """, "presets": [ { "name": "Normal" } ]""");
        var generator = profile.Stations![0].Presets[0].ExternalGenerator!;
        generator.TextUrl = generator.VoiceUrl = generator.Remarks = string.Empty;

        repository.Save(profile);

        var station = ReadStation(profile.Id);
        Assert.Equal(["identifier", "name", "presets", "id"], station.Select(x => x.Key));
        Assert.Equal(["name", "id"], station["presets"]![0]!.AsObject().Select(x => x.Key));
        Assert.Equal(Profile.CurrentVersion,
            JsonNode.Parse(File.ReadAllText(PathProvider.GetProfilePath(profile.Id)))!["version"]!.GetValue<int>());
    }

    [Fact]
    public async Task Save_ChangedStationSettings_LoadsTheSame()
    {
        var (repository, _) = Create();
        var profile = await LoadWritten(repository, string.Empty);
        var station = profile.Stations![0];
        station.NotamsSeparator = string.Empty;
        station.CodeRange = new CodeRangeMeta('A', 'M');
        station.AtisVoice.SpeechRate = 200;
        station.Presets.Add(new AtisPreset { Name = "Normal", Template = "[FACILITY]" });
        station.Presets[0].ExternalGenerator!.TextUrl = "example.com";
        station.NotamDefinitions.Add(new StaticDefinition(string.Empty, 0));
        station.AirportConditionDefinitions.Add(new StaticDefinition("Closed", 1, enabled: false));
        station.Contractions.Add(new ContractionMeta { VariableName = "A", Text = "A", Voice = string.Empty });

        repository.Save(profile);

        var saved = ReadStation(profile.Id);
        Assert.Equal(string.Empty, saved["notamsSeparator"]!.GetValue<string>());
        Assert.Null(saved["airportConditionsSeparator"]);
        Assert.Equal("""{"textUrl":"example.com"}""", saved["presets"]![0]!["externalGenerator"]!.ToJsonString());

        var loaded = (await repository.LoadById(profile.Id))!.Stations![0];
        Assert.Equal(JsonSerializer.Serialize(station, SourceGenerationContext.NewDefault.AtisStation),
            JsonSerializer.Serialize(loaded, SourceGenerationContext.NewDefault.AtisStation));
    }

    [Fact]
    public async Task Save_MetarPollingInterval_PersistsAndLoads()
    {
        var (repository, _) = Create();
        var profile = await LoadWritten(repository, string.Empty);
        var station = profile.Stations![0];
        station.CustomMetarUrl = "https://custom.example.com/{icao}";
        station.MetarPollingIntervalSeconds = 45;

        repository.Save(profile);

        // The option is exposed only in the profile JSON, so the key name is part of the contract.
        var saved = ReadStation(profile.Id);
        Assert.Equal("https://custom.example.com/{icao}", saved["customMetarUrl"]!.GetValue<string>());
        Assert.Equal(45, saved["metarPollingIntervalSeconds"]!.GetValue<int>());

        var loaded = (await repository.LoadById(profile.Id))!.Stations![0];
        Assert.Equal(JsonSerializer.Serialize(station, SourceGenerationContext.NewDefault.AtisStation),
            JsonSerializer.Serialize(loaded, SourceGenerationContext.NewDefault.AtisStation));
    }

    [Fact]
    public async Task Export_RemovesListedStationAndPresetDefaults()
    {
        var (repository, _) = Create();
        const string preset = """{"name":"Normal","externalGenerator":{"enabled":false,"textUrl":"","remarks":""}}""";
        var profile = await LoadWritten(repository, $", \"frequency\": 0, \"presets\": [ {preset} ]");
        repository.Save(profile);
        Assert.Equal("""{"enabled":false,"textUrl":"","remarks":""}""",
            ReadStation(profile.Id)["presets"]![0]!["externalGenerator"]!.ToJsonString());
        var path = Path.Combine(_appDataPath, "export.json");

        repository.Export(profile, path);

        var exported = JsonNode.Parse(await File.ReadAllTextAsync(path))!["stations"]![0]!.AsObject();
        Assert.Equal(["id", "identifier", "name", "presets"], exported.Select(x => x.Key).Order());
        Assert.Equal(["name", "id"], exported["presets"]![0]!.AsObject().Select(x => x.Key));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Version4Profile_UpdatesFormerWeatherDefaults(bool import)
    {
        var (repository, _) = Create();
        const string types = """{"DS":{"text":"DS","spoken":"Duststorm"},"RA":{"text":"RA","spoken":"Rain"},"DU":{"text":"DU","spoken":"Brown Stuff"}}""";
        var id = Guid.NewGuid().ToString();
        var json = MinimalProfile(id, $", \"atisFormat\": {{ \"presentWeather\": {{ \"presentWeatherTypes\": {types} }} }}")
            .Replace($"\"version\": {Profile.CurrentVersion}", "\"version\": 4");
        var path = import ? Path.Combine(_appDataPath, "import.json") : PathProvider.GetProfilePath(id);
        await File.WriteAllTextAsync(path, json);

        var profile = import ? await repository.Import(path) : (await repository.LoadById(id))!;

        Assert.Equal(Profile.CurrentVersion, profile.Version);
        Assert.Equal(
            """{"presentWeather":{"presentWeatherTypes":{"DS":{"text":"DS","spoken":"dust storm"},"RA":{"text":"RA","spoken":"rain"},"DU":{"text":"DU","spoken":"Brown Stuff"}}}}""",
            ReadFormat(profile.Id)!.ToJsonString());
    }

    private static JsonObject ReadStation(string id)
    {
        return JsonNode.Parse(File.ReadAllText(PathProvider.GetProfilePath(id)))!["stations"]![0]!.AsObject();
    }

    private static string MinimalProfile(string id, string stationProperties) => $$"""
        {
          "name": "Minimal",
          "id": "{{id}}",
          "version": {{Profile.CurrentVersion}},
          "stations": [ { "identifier": "EGLL", "name": "Heathrow"{{stationProperties}} } ]
        }
        """;

    private static async Task<Profile> LoadWritten(ProfileRepository repository, string stationProperties)
    {
        var id = Guid.NewGuid().ToString();
        await File.WriteAllTextAsync(PathProvider.GetProfilePath(id), MinimalProfile(id, stationProperties));
        return await repository.LoadById(id) ?? throw new InvalidOperationException("Profile not loaded");
    }

    private static JsonNode? ReadFormat(string id)
    {
        return JsonNode.Parse(File.ReadAllText(PathProvider.GetProfilePath(id)))!["stations"]![0]!["atisFormat"];
    }

    private (ProfileRepository Repository, FakeDownloader Downloader) Create()
    {
        var downloader = new FakeDownloader();
        return (new ProfileRepository(downloader, new AppConfig()), downloader);
    }

    private static Profile SaveLocalProfile(ProfileRepository repository, string name)
    {
        var profile = new Profile { Name = name, UpdateUrl = UpdateUrl, UpdateSerial = 1 };
        repository.Save(profile);
        return profile;
    }

    private sealed class FakeDownloader : IDownloader
    {
        public Profile? RemoteProfile { get; set; }

        public Task<HttpResponseMessage> GetAsync(string url, string? jwtToken = null)
        {
            var response = RemoteProfile == null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(RemoteProfile, SourceGenerationContext.NewDefault.Profile)),
                };
            return Task.FromResult(response);
        }

        public Task<string> DownloadStringAsync(string url) => throw new NotSupportedException();

        public Task DownloadFileAsync(string url, string path, IProgress<int> progress) => throw new NotSupportedException();

        public Task<byte[]> DownloadBytesAsync(string url, IProgress<int> progress) => throw new NotSupportedException();

        public Task<HttpResponseMessage> PostJsonResponse(string url, string jsonContent, string? jwtToken = null,
            CancellationToken? cancellationToken = null) => throw new NotSupportedException();

        public Task PostJson(string url, string jsonContent, string? jwtToken = null,
            CancellationToken? cancellationToken = null) => throw new NotSupportedException();

        public Task Delete(string url, string? jwtToken = null, CancellationToken? cancellationToken = null)
            => throw new NotSupportedException();

        public Task<HttpResponseMessage> PutJson(string url, string jsonContent, string? jwtToken = null,
            CancellationToken? cancellationToken = null) => throw new NotSupportedException();

        public Task<Stream> PostJsonDownloadAsync(string url, string jsonContent,
            CancellationToken? cancellationToken = null) => throw new NotSupportedException();
    }
}
