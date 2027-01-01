// <copyright file="MockMetarRepository.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Avalonia.Threading;
using Vatsim.Vatis.Events;
using Vatsim.Vatis.Events.EventBus;
using Vatsim.Vatis.Io;
using Vatsim.Vatis.Weather.Decoder.Entity;

namespace Vatsim.Vatis.Weather;

/// <summary>
/// Provides a mock implementation of the <see cref="IMetarRepository"/> interface, intended for testing purposes.
/// </summary>
public class MockMetarRepository : IMetarRepository
{
    private const int DefaultUpdateIntervalSeconds = 300;
    private readonly IDownloader _downloader;
    private readonly Decoder.MetarDecoder _metarDecoder;
    private readonly string _localMetarServiceUrl = $"http://{IPAddress.Loopback}:5500/metar?id=";
    private readonly DispatcherTimer _customUpdateTimer;
    private readonly Dictionary<string, string> _customUrls = [];
    private readonly Dictionary<string, int> _customIntervals = [];
    private readonly Dictionary<string, DateTime> _lastCustomFetch = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="MockMetarRepository"/> class.
    /// </summary>
    /// <param name="downloader">The implementation of <see cref="IDownloader"/> used to handle downloading operations.</param>
    public MockMetarRepository(IDownloader downloader)
    {
        _downloader = downloader;
        _metarDecoder = new Decoder.MetarDecoder();

        // Mirror the real repository: stations with a custom URL poll at their own interval,
        // and the timer ticks at the shortest interval in use.
        _customUpdateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(DefaultUpdateIntervalSeconds) };
        _customUpdateTimer.Tick += async (_, _) => { await UpdateCustomAsync(); };
        _customUpdateTimer.Start();
    }

    /// <summary>
    /// Gets the interval of the timer that polls custom METAR sources.
    /// </summary>
    internal TimeSpan CustomUpdateTimerInterval => _customUpdateTimer.Interval;

    /// <inheritdoc />
    public async Task<DecodedMetar?> GetMetar(string station, bool monitor = false, bool triggerMessageBus = true,
        string? customUrl = null, int pollingIntervalSeconds = 0)
    {
        if (!string.IsNullOrWhiteSpace(customUrl))
        {
            if (monitor)
            {
                _customUrls[station] = customUrl.Trim();
                _customIntervals[station] = pollingIntervalSeconds > 0
                    ? pollingIntervalSeconds
                    : DefaultUpdateIntervalSeconds;
                _lastCustomFetch[station] = DateTime.UtcNow;
                RefreshCustomTimerInterval();
            }

            var customMetar = await FetchCustomMetarAsync(station, customUrl.Trim());
            if (customMetar != null)
            {
                if (triggerMessageBus)
                {
                    EventBus.Instance.Publish(new MetarReceived(customMetar));
                }

                return customMetar;
            }
        }

        var metar = await _downloader.DownloadStringAsync(_localMetarServiceUrl + station);
        if (!string.IsNullOrEmpty(metar))
        {
            var decodedMetar = _metarDecoder.ParseNotStrict(metar);
            EventBus.Instance.Publish(new MetarReceived(decodedMetar));
            return decodedMetar;
        }

        Serilog.Log.Warning("MockMetarRepository: no METAR for {Station} from {Url}", station,
            _localMetarServiceUrl + station);
        return null;
    }

    /// <inheritdoc />
    public async Task<Dictionary<string, DecodedMetar>> GetMetars(IEnumerable<string> stations, string? customUrl = null)
    {
        var result = new Dictionary<string, DecodedMetar>(StringComparer.OrdinalIgnoreCase);
        var stationList = stations.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (stationList.Count == 0)
        {
            return result;
        }

        var metar = await _downloader.DownloadStringAsync(_localMetarServiceUrl + string.Join(',', stationList));
        if (string.IsNullOrEmpty(metar))
        {
            Serilog.Log.Warning("MockMetarRepository: no METARs from {Url}",
                _localMetarServiceUrl + string.Join(',', stationList));
            return result;
        }

        foreach (var line in metar.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var decoded = _metarDecoder.ParseNotStrict(line);
                result[decoded.Icao] = decoded;
            }
            catch
            {
                // Skip unparsable lines.
            }
        }

        return result;
    }

    /// <inheritdoc />
    public void RemoveMetar(string station)
    {
        _customUrls.Remove(station);
        _customIntervals.Remove(station);
        _lastCustomFetch.Remove(station);
        RefreshCustomTimerInterval();
    }

    /// <summary>
    /// Determines whether the custom METAR for <paramref name="station"/> is due for a fetch at
    /// <paramref name="now"/>, based on the station's configured polling interval and last fetch time.
    /// </summary>
    /// <param name="station">The station identifier.</param>
    /// <param name="now">The current time, compared against the station's last fetch time.</param>
    /// <returns>
    /// true if the station is monitored with a custom URL and its polling interval has elapsed; otherwise false.
    /// </returns>
    internal bool ShouldFetchCustomMetar(string station, DateTime now)
    {
        if (!_customUrls.ContainsKey(station))
        {
            return false;
        }

        var interval = _customIntervals.TryGetValue(station, out var seconds) ? seconds : DefaultUpdateIntervalSeconds;
        return (now - _lastCustomFetch.GetValueOrDefault(station)).TotalSeconds >= interval;
    }

    private async Task UpdateCustomAsync()
    {
        var now = DateTime.UtcNow;
        foreach (var (station, url) in _customUrls)
        {
            if (!ShouldFetchCustomMetar(station, now))
            {
                continue;
            }

            _lastCustomFetch[station] = now;
            var metar = await FetchCustomMetarAsync(station, url);
            if (metar != null)
            {
                EventBus.Instance.Publish(new MetarReceived(metar));
            }
            else
            {
                // Custom source unavailable, fall back to the local mock service.
                var fallback = await _downloader.DownloadStringAsync(_localMetarServiceUrl + station);
                if (!string.IsNullOrEmpty(fallback))
                {
                    var decoded = _metarDecoder.ParseNotStrict(fallback);
                    EventBus.Instance.Publish(new MetarReceived(decoded));
                }
            }
        }
    }

    /// <summary>
    /// Sets the custom timer to the shortest polling interval currently in use.
    /// </summary>
    private void RefreshCustomTimerInterval()
    {
        var interval = _customIntervals.Count == 0
            ? DefaultUpdateIntervalSeconds
            : _customIntervals.Values.Min();
        _customUpdateTimer.Interval = TimeSpan.FromSeconds(interval);
    }

    private async Task<DecodedMetar?> FetchCustomMetarAsync(string station, string urlTemplate)
    {
        try
        {
            var url = urlTemplate.Replace("{icao}", station, StringComparison.OrdinalIgnoreCase);
            var response = await _downloader.DownloadStringAsync(url);
            foreach (var line in response.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var metar = _metarDecoder.ParseNotStrict(line.Trim());
                if (string.Equals(metar.Icao, station, StringComparison.OrdinalIgnoreCase))
                {
                    return metar;
                }
            }
        }
        catch (Exception)
        {
            // Fall back to the local mock service.
        }

        return null;
    }
}
