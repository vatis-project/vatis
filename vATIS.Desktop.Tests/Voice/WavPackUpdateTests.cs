// <copyright file="WavPackUpdateTests.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Vatsim.Vatis.Config;
using Vatsim.Vatis.Io;
using Vatsim.Vatis.Voice.WavPack;
using Xunit;

namespace Vatsim.Vatis.Tests.Voice;

[Collection("AppData")]
public sealed class WavPackUpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "vatis-packupdate-" + Guid.NewGuid().ToString("N"));
    private readonly string _source;

    public WavPackUpdateTests()
    {
        PathProvider.SetAppDataPath(Path.Combine(_root, "appdata"));
        _source = Path.Combine(_root, "source");
        Directory.CreateDirectory(_source);
        File.WriteAllBytes(Path.Combine(_source, "one.wav"), Wav());
    }

    public void Dispose()
    {
        PathProvider.SetAppDataPath(string.Empty);
        Directory.Delete(_root, true);
    }

    [Fact]
    public void Import_ReplacesPackWithSameIdInsteadOfDuplicating()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1);
        var first = WavPackLibrary.Import(_source);

        File.WriteAllBytes(Path.Combine(_source, "two.wav"), Wav());
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 2, clips: new() { ["ONE"] = "one.wav", ["TWO"] = "two.wav" });
        var second = WavPackLibrary.Import(_source);

        Assert.Equal(WavPackImportOutcome.Updated, second.Outcome);
        Assert.Equal(first.Pack.Id, second.Pack.Id);
        Assert.Equal(first.Pack.Folder, second.Pack.Folder);
        Assert.Single(WavPackLibrary.List());
        Assert.True(File.Exists(Path.Combine(second.Pack.Folder, "two.wav")));
        Assert.NotNull(new WavPackService().Build("TWO", second.Pack.Folder).Pcm);
    }

    [Fact]
    public async Task CheckForUpdates_ReplacesPackInPlaceWhenSerialIsNewer()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1);
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"name":"Remote Name","id":"uk-pack","updateSerial":2,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""",
            Clips = { ["one.wav"] = Wav(), ["two.wav"] = Wav() }
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Single(results);
        Assert.Contains("updated to serial 2", results[0]);
        Assert.Equal(pack.Id, Assert.Single(WavPackLibrary.List()).Id);
        Assert.Equal(pack.Folder, WavPackLibrary.FolderForId(pack.Id!));

        var manifest = WavPackManifestStore.Load(pack.Folder!);
        Assert.Equal(2, manifest.UpdateSerial);
        Assert.Equal("My Pack", manifest.Name); // the library name survives a remote rename
        Assert.True(File.Exists(Path.Combine(pack.Folder!, "two.wav")));
    }

    [Fact]
    public async Task CheckForUpdates_LeavesPackAloneWhenSerialIsNotNewer()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 3);
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"name":"My Pack","id":"uk-pack","updateSerial":3,"gapMs":0,"clips":{"ONE":"one.wav"}}"""
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Empty(results);
        Assert.Equal(pack.Folder, WavPackLibrary.FolderForId(pack.Id!));
        Assert.Equal(1, downloader.ManifestRequests); // the manifest is fetched, the clips are not
    }

    [Fact]
    public async Task CheckForUpdates_SkipsPacksWithoutAnUpdateUrl()
    {
        WriteManifest(_source, "My Pack", id: null, serial: null);
        WavPackLibrary.Import(_source);

        var downloader = new FakeDownloader { Manifest = "{}" };

        Assert.Empty(await new WavPackUpdateService(downloader).CheckForUpdates());
        Assert.Equal(0, downloader.ManifestRequests);
    }

    [Fact]
    public async Task CheckForUpdates_UpdatesFromAZipArchive()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1, zipUrl: "https://example.com/packs/uk/pack.zip");
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":4,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""",
            Zip = Zip(new (string, byte[])[]
            {
                ("manifest.json", System.Text.Encoding.UTF8.GetBytes(
                    """{"id":"uk-pack","updateSerial":4,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""")),
                ("one.wav", Wav()),
                ("two.wav", Wav())
            })
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Single(results);
        Assert.Contains("updated to serial 4", results[0]);
        Assert.Equal(pack.Id, Assert.Single(WavPackLibrary.List()).Id);
        Assert.True(File.Exists(Path.Combine(pack.Folder!, "two.wav")));
    }

    [Fact]
    public async Task CheckForUpdates_UpdatesFromAZipWrappedInATopFolder()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1, zipUrl: "https://example.com/packs/uk/pack.zip");
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":2,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""",
            Zip = Zip(new (string, byte[])[]
            {
                ("uk/manifest.json", System.Text.Encoding.UTF8.GetBytes(
                    """{"id":"uk-pack","updateSerial":2,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""")),
                ("uk/one.wav", Wav()),
                ("uk/two.wav", Wav())
            })
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Single(results);
        Assert.True(File.Exists(Path.Combine(pack.Folder!, "two.wav")));
    }

    [Fact]
    public async Task CheckForUpdates_DownloadsASeparateArchiveWhenTheManifestReportsANewerSerial()
    {
        File.WriteAllBytes(Path.Combine(_source, "two.wav"), Wav());
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1,
            clips: new() { ["ONE"] = "one.wav", ["TWO"] = "two.wav" },
            zipUrl: "https://example.com/packs/uk/pack.zip");
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":4,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""",
            Zip = Zip(new (string, byte[])[]
            {
                ("manifest.json", System.Text.Encoding.UTF8.GetBytes(
                    """{"id":"uk-pack","updateSerial":4,"gapMs":0,"clips":{"ONE":"one.wav","TWO":"two.wav"}}""")),
                ("one.wav", Wav()),
                ("two.wav", Wav())
            })
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Contains("updated to serial 4", Assert.Single(results));
        Assert.True(File.Exists(Path.Combine(pack.Folder!, "two.wav")));
    }

    [Fact]
    public async Task CheckForUpdates_DoesNotDownloadTheArchiveWhenTheSerialIsUnchanged()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 4,
            zipUrl: "https://example.com/packs/uk/pack.zip");
        WavPackLibrary.Import(_source);

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":4,"gapMs":0,"clips":{"ONE":"one.wav"}}""",
            Zip = ZipText(("manifest.json", """{"id":"uk-pack","updateSerial":4,"gapMs":0,"clips":{"ONE":"one.wav"}}"""))
        };

        Assert.Empty(await new WavPackUpdateService(downloader).CheckForUpdates());
        Assert.Equal(0, downloader.ZipRequests);
    }

    [Fact]
    public async Task CheckForUpdates_UsesASmallUpdateDocumentInsteadOfTheFullManifest()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1,
            zipUrl: "https://example.com/packs/uk/pack.zip");
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":3,"updateZipUrl":"https://example.com/packs/uk/pack.zip"}""",
            Zip = Zip(new (string, byte[])[]
            {
                ("manifest.json", System.Text.Encoding.UTF8.GetBytes(
                    """{"id":"uk-pack","updateSerial":3,"gapMs":0,"clips":{"ONE":"one.wav"}}""")),
                ("one.wav", Wav())
            })
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Contains("updated to serial 3", Assert.Single(results));
        Assert.True(File.Exists(Path.Combine(pack.Folder!, "one.wav")));
    }

    [Fact]
    public async Task CheckForUpdates_FallsBackToTheManifestUrlWhenThereIsNoArchive()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1);
        var pack = WavPackLibrary.Import(_source).Pack;

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":2,"manifestUrl":"https://example.com/packs/uk/manifest.json"}"""
        };
        downloader.Clips["one.wav"] = Wav();

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Contains("updated to serial 2", Assert.Single(results));
        Assert.Equal(pack.Id, Assert.Single(WavPackLibrary.List()).Id);
    }

    [Fact]
    public async Task CheckForUpdates_ReportsAnUpdateDocumentWithNothingToDownloadFrom()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1);
        WavPackLibrary.Import(_source);

        var downloader = new FakeDownloader { Manifest = """{"id":"uk-pack","updateSerial":2}""" };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Contains("no updateZipUrl or manifestUrl", Assert.Single(results));
    }

    [Fact]
    public async Task CheckForUpdates_RejectsAnUpdateUrlThatPointsAtAnArchive()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1, url: "https://example.com/packs/uk/pack.zip");
        WavPackLibrary.Import(_source);

        var results = await new WavPackUpdateService(new FakeDownloader()).CheckForUpdates();

        Assert.Contains("updateUrl must point at a manifest.json", Assert.Single(results));
    }

    [Fact]
    public async Task CheckForUpdates_ReportsAZipWithoutAManifest()
    {
        WriteManifest(_source, "My Pack", id: "uk-pack", serial: 1, zipUrl: "https://example.com/packs/uk/pack.zip");
        WavPackLibrary.Import(_source);

        var downloader = new FakeDownloader
        {
            Manifest = """{"id":"uk-pack","updateSerial":2,"gapMs":0,"clips":{"ONE":"one.wav"}}""",
            Zip = ZipText(("readme.txt", "hi"))
        };

        var results = await new WavPackUpdateService(downloader).CheckForUpdates();

        Assert.Single(results);
        Assert.Contains("does not contain a manifest.json", results[0]);
    }

    private static byte[] Zip(params (string Name, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] ZipText(params (string Name, string Content)[] entries) =>
        Zip(entries.Select(e => (e.Name, System.Text.Encoding.UTF8.GetBytes(e.Content))).ToArray());

    private void WriteManifest(string folder, string name, string? id, int? serial,
        Dictionary<string, string>? clips = null, string? url = null, string? zipUrl = null)
    {
        clips ??= new() { ["ONE"] = "one.wav" };
        var manifest = new WavPackManifest
        {
            Name = name,
            Id = id,
            UpdateSerial = serial,
            UpdateUrl = id == null ? null : url ?? "https://example.com/packs/uk/manifest.json",
            UpdateZipUrl = zipUrl,
            GapMs = 0,
            Clips = clips
        };

        File.WriteAllText(Path.Combine(folder, WavPackManifestStore.FileName),
            System.Text.Json.JsonSerializer.Serialize(manifest));
    }

    private static byte[] Wav()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(new[] { 'R', 'I', 'F', 'F' });
            writer.Write(36 + 4);
            writer.Write(new[] { 'W', 'A', 'V', 'E' });
            writer.Write(new[] { 'f', 'm', 't', ' ' });
            writer.Write(16);
            writer.Write((short) 1);
            writer.Write((short) 1);
            writer.Write(48000);
            writer.Write(48000 * 2);
            writer.Write((short) 2);
            writer.Write((short) 16);
            writer.Write(new[] { 'd', 'a', 't', 'a' });
            writer.Write(4);
            writer.Write((short) 0);
        }

        return stream.ToArray();
    }

    private sealed class FakeDownloader : IDownloader
    {
        public string Manifest { get; set; } = "{}";

        public Dictionary<string, byte[]> Clips { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Set when the update URL points at a zip archive.</summary>
        public byte[]? Zip { get; set; }

        public int ManifestRequests { get; private set; }

        public int ZipRequests { get; private set; }

        public Task<string> DownloadStringAsync(string url)
        {
            ManifestRequests++;
            return Task.FromResult(Manifest);
        }

        public Task<byte[]> DownloadBytesAsync(string url, IProgress<int> progress)
        {
            if (Zip != null)
            {
                ZipRequests++;
                return Task.FromResult(Zip);
            }

            var name = Path.GetFileName(url);
            return Task.FromResult(Clips[name]);
        }

        public Task<HttpResponseMessage> GetAsync(string url, string? jwtToken = null)
            => throw new NotSupportedException();

        public Task DownloadFileAsync(string url, string path, IProgress<int> progress)
            => throw new NotSupportedException();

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
