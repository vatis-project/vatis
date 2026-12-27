// <copyright file="MockMetarRepository.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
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
    private readonly IDownloader _downloader;
    private readonly Decoder.MetarDecoder _metarDecoder;
    private readonly string _localMetarServiceUrl = $"http://{IPAddress.Loopback}:5500/metar?id=";

    /// <summary>
    /// Initializes a new instance of the <see cref="MockMetarRepository"/> class.
    /// </summary>
    /// <param name="downloader">The implementation of <see cref="IDownloader"/> used to handle downloading operations.</param>
    public MockMetarRepository(IDownloader downloader)
    {
        _downloader = downloader;
        _metarDecoder = new Decoder.MetarDecoder();
    }

    /// <inheritdoc />
    public async Task<DecodedMetar?> GetMetar(string station, bool monitor = false, bool triggerMessageBus = true,
        string? customUrl = null, int pollingIntervalSeconds = 0)
    {
        if (!string.IsNullOrWhiteSpace(customUrl))
        {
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
        // Ignore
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
