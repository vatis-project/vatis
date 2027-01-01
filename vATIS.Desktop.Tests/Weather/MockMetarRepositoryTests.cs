// <copyright file="MockMetarRepositoryTests.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Vatsim.Vatis.Io;
using Vatsim.Vatis.Weather;
using Xunit;

namespace Vatsim.Vatis.Tests.Weather;

public class MockMetarRepositoryTests
{
    private const string LocalUrl = "http://127.0.0.1:5500/metar?id=";
    private const string EfhkMetar = "METAR EFHK 101050Z 05015KT 9999 OVC006 M00/M01 Q1005=";
    private const string EgllMetar = "METAR EGLL 101050Z 24010KT 9999 FEW020 12/08 Q1015=";

    private static (MockMetarRepository Repository, FakeDownloader Downloader) Create()
    {
        var downloader = new FakeDownloader();
        return (new MockMetarRepository(downloader), downloader);
    }

    [Fact]
    public async Task GetMetar_WithCustomUrlAndMonitor_RegistersPollingInterval()
    {
        var (repository, downloader) = Create();
        downloader.Responses["https://custom.example.com/EFHK"] = EfhkMetar;
        var start = DateTime.UtcNow;

        var metar = await repository.GetMetar("EFHK", monitor: true, triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}", pollingIntervalSeconds: 60);

        Assert.NotNull(metar);
        Assert.Equal(TimeSpan.FromSeconds(60), repository.CustomUpdateTimerInterval);
        Assert.False(repository.ShouldFetchCustomMetar("EFHK", start.AddSeconds(30)));
        Assert.True(repository.ShouldFetchCustomMetar("EFHK", start.AddSeconds(120)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task GetMetar_WithNonPositiveInterval_UsesDefaultInterval(int pollingIntervalSeconds)
    {
        var (repository, downloader) = Create();
        downloader.Responses["https://custom.example.com/EFHK"] = EfhkMetar;
        var start = DateTime.UtcNow;

        await repository.GetMetar("EFHK", monitor: true, triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}", pollingIntervalSeconds: pollingIntervalSeconds);

        // The default interval is 300 seconds, so the station is not due before then but is after.
        Assert.False(repository.ShouldFetchCustomMetar("EFHK", start.AddSeconds(299)));
        Assert.True(repository.ShouldFetchCustomMetar("EFHK", start.AddSeconds(600)));
    }

    [Fact]
    public async Task GetMetar_WithoutMonitor_DoesNotRegisterPolling()
    {
        var (repository, downloader) = Create();
        downloader.Responses["https://custom.example.com/EFHK"] = EfhkMetar;

        await repository.GetMetar("EFHK", triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}", pollingIntervalSeconds: 60);

        Assert.False(repository.ShouldFetchCustomMetar("EFHK", DateTime.UtcNow.AddHours(1)));
        Assert.Equal(TimeSpan.FromSeconds(300), repository.CustomUpdateTimerInterval);
    }

    [Fact]
    public async Task RemoveMetar_ClearsCustomPollingState()
    {
        var (repository, downloader) = Create();
        downloader.Responses["https://custom.example.com/EFHK"] = EfhkMetar;

        await repository.GetMetar("EFHK", monitor: true, triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}", pollingIntervalSeconds: 60);

        repository.RemoveMetar("EFHK");

        Assert.False(repository.ShouldFetchCustomMetar("EFHK", DateTime.UtcNow.AddHours(1)));
        Assert.Equal(TimeSpan.FromSeconds(300), repository.CustomUpdateTimerInterval);
    }

    [Fact]
    public async Task CustomUpdateTimerInterval_TracksShortestMonitoredInterval()
    {
        var (repository, downloader) = Create();
        downloader.Responses["https://custom.example.com/EFHK"] = EfhkMetar;
        downloader.Responses["https://custom.example.com/EGLL"] = EgllMetar;

        Assert.Equal(TimeSpan.FromSeconds(300), repository.CustomUpdateTimerInterval);

        await repository.GetMetar("EFHK", monitor: true, triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}", pollingIntervalSeconds: 60);
        Assert.Equal(TimeSpan.FromSeconds(60), repository.CustomUpdateTimerInterval);

        await repository.GetMetar("EGLL", monitor: true, triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}", pollingIntervalSeconds: 30);
        Assert.Equal(TimeSpan.FromSeconds(30), repository.CustomUpdateTimerInterval);

        repository.RemoveMetar("EGLL");
        Assert.Equal(TimeSpan.FromSeconds(60), repository.CustomUpdateTimerInterval);

        repository.RemoveMetar("EFHK");
        Assert.Equal(TimeSpan.FromSeconds(300), repository.CustomUpdateTimerInterval);
    }

    [Fact]
    public async Task GetMetar_WithCustomUrl_FallsBackToLocalServiceWhenCustomFails()
    {
        var (repository, downloader) = Create();
        downloader.Responses[LocalUrl + "EFHK"] = EfhkMetar;

        // No response registered for the custom URL, so the fake downloader throws.
        var metar = await repository.GetMetar("EFHK", triggerMessageBus: false,
            customUrl: "https://custom.example.com/{icao}");

        Assert.NotNull(metar);
        Assert.Equal(2, downloader.RequestedUrls.Count);
        Assert.StartsWith("https://custom.example.com/EFHK", downloader.RequestedUrls[0]);
        Assert.Equal(LocalUrl + "EFHK", downloader.RequestedUrls[1]);
    }

    /// <summary>
    /// Serves canned responses keyed by URL. Unknown URLs throw, like a failed request.
    /// </summary>
    private sealed class FakeDownloader : IDownloader
    {
        public Dictionary<string, string> Responses { get; } = [];

        public List<string> RequestedUrls { get; } = [];

        public Task<string> DownloadStringAsync(string url)
        {
            RequestedUrls.Add(url);
            return Responses.TryGetValue(url, out var response)
                ? Task.FromResult(response)
                : throw new HttpRequestException($"No response for {url}");
        }

        public Task<HttpResponseMessage> GetAsync(string url, string? jwtToken = null) => throw new NotSupportedException();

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
