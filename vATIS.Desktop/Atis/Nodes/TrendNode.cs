// <copyright file="TrendNode.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Weather.Decoder.Entity;

namespace Vatsim.Vatis.Atis.Nodes;

/// <summary>
/// Represents an ATIS node that provides trend information.
/// </summary>
public class TrendNode : BaseNode<TrendForecast>
{
    /// <inheritdoc/>
    public override void Parse(DecodedMetar metar)
    {
        if (Station == null)
            return;

        var voiceAtis = new List<string>();
        var textAtis = new List<string>();

        var station = ResolveTrendStation();
        var decodedTrend = new DecodedMetar();
        ProcessTrendForecast(metar.TrendForecast, decodedTrend, voiceAtis, textAtis, station);

        if (metar.TrendForecastFuture != null)
        {
            var futureDecodedTrend = new DecodedMetar();
            ProcessTrendForecast(metar.TrendForecastFuture, futureDecodedTrend, voiceAtis, textAtis, station, isFuture: true);
        }

        var voice = string.Join(" ", voiceAtis);
        var text = string.Join(" ", textAtis);

        // The templates only wrap an actual forecast, not the "not available" text.
        if (metar.TrendForecast != null)
        {
            voice = ApplyTemplate(Station.AtisFormat.Trend.TemplateVoice, voice);
            text = ApplyTemplate(Station.AtisFormat.Trend.TemplateText, text);
        }

        VoiceAtis = voice;
        TextAtis = text;
    }

    /// <inheritdoc/>
    public override string ParseTextVariables(TrendForecast node, string? format)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override string ParseVoiceVariables(TrendForecast node, string? format)
    {
        throw new NotImplementedException();
    }

    private static string ApplyTemplate(string? template, string trend)
    {
        if (template == null)
            return trend;

        return Regex.Replace(template, "{Trend}", trend.Replace("$", "$$"), RegexOptions.IgnoreCase).Trim();
    }

    /// <summary>
    /// Returns the station the trend groups are rendered against. When the trend format carries overrides, they are
    /// applied to a copy of the station format so the prevailing sections stay untouched.
    /// </summary>
    private AtisStation ResolveTrendStation()
    {
        var trend = Station.AtisFormat.Trend;
        if (trend.SurfaceWind is null && trend.Visibility is null &&
            trend.PresentWeather is null && trend.Clouds is null)
        {
            return Station;
        }

        var format = Station.AtisFormat.Clone();
        if (trend.SurfaceWind != null)
        {
            format.SurfaceWind = trend.SurfaceWind;
        }

        if (trend.Visibility != null)
        {
            format.Visibility = trend.Visibility;
        }

        if (trend.PresentWeather != null)
        {
            format.PresentWeather = trend.PresentWeather;
        }

        if (trend.Clouds != null)
        {
            format.Clouds = trend.Clouds;
        }

        return new AtisStation
        {
            Id = Station.Id,
            Identifier = Station.Identifier,
            Name = Station.Name,
            AtisType = Station.AtisType,
            AtisFormat = format,
        };
    }

    private void ProcessTrendForecast(TrendForecast? forecast, DecodedMetar decodedTrend, List<string> voiceAtis,
        List<string> textAtis, AtisStation station, bool isFuture = false)
    {
        if (forecast == null)
        {
            if (!string.IsNullOrEmpty(station.AtisFormat.Trend.NotAvailableVoice))
            {
                voiceAtis.Add(station.AtisFormat.Trend.NotAvailableVoice);
            }

            if (!string.IsNullOrEmpty(station.AtisFormat.Trend.NotAvailableText))
            {
                textAtis.Add(station.AtisFormat.Trend.NotAvailableText);
            }

            return;
        }

        switch (forecast.ChangeIndicator)
        {
            case TrendForecastType.Becoming:
                voiceAtis.Add(station.AtisFormat.Trend.BecomingVoice ?? "BECOMING");
                textAtis.Add(station.AtisFormat.Trend.BecomingText ?? "BECMG");
                break;
            case TrendForecastType.Temporary:
                voiceAtis.Add(station.AtisFormat.Trend.TemporaryVoice ?? "TEMPORARY");
                textAtis.Add(station.AtisFormat.Trend.TemporaryText ?? "TEMPO");
                break;
            case TrendForecastType.NoSignificantChanges:
                voiceAtis.Add(station.AtisFormat.Trend.NosigVoice ?? "NO SIGNIFICANT CHANGES");
                textAtis.Add(station.AtisFormat.Trend.NosigText ?? "NOSIG");
                break;
        }

        if (forecast.AtTime != null)
        {
            if (int.TryParse(forecast.AtTime, out var time))
            {
                voiceAtis.Add($"AT {time.ToSerialFormat()}.");
            }

            textAtis.Add($"AT{forecast.AtTime}");
        }

        if (forecast.FromTime != null)
        {
            if (int.TryParse(forecast.FromTime, out var time))
            {
                voiceAtis.Add($"FROM {time.ToSerialFormat()}.");
            }

            textAtis.Add($"FM{forecast.FromTime}");
        }

        if (forecast.UntilTime != null)
        {
            if (int.TryParse(forecast.UntilTime, out var time))
            {
                voiceAtis.Add($"UNTIL {time.ToSerialFormat()}.");
            }

            textAtis.Add($"TL{forecast.UntilTime}");
        }

        TrendForecastDecoder.Decode(forecast, decodedTrend);

        if (decodedTrend.SurfaceWind != null)
        {
            var node = NodeParser.Parse<SurfaceWindNode, SurfaceWind>(decodedTrend, station);
            voiceAtis.Add(node.VoiceAtis);
            textAtis.Add(node.TextAtis);
        }

        if (decodedTrend.Cavok)
        {
            voiceAtis.Add(station.AtisFormat.Visibility.CavokVoice);
            textAtis.Add(station.AtisFormat.Visibility.CavokText);
        }
        else if (decodedTrend.Visibility != null)
        {
            var node = NodeParser.Parse<PrevailingVisibilityNode, Visibility>(decodedTrend, station);
            voiceAtis.Add(node.VoiceAtis);
            textAtis.Add(node.TextAtis);
        }

        if (decodedTrend.PresentWeather.Count > 0)
        {
            foreach (var weatherType in decodedTrend.PresentWeather)
            {
                if (string.IsNullOrEmpty(weatherType.RawValue))
                    continue;

                if (station.AtisFormat.PresentWeather.PresentWeatherTypes.TryGetValue(weatherType.RawValue.Trim(), out var type))
                {
                    voiceAtis.Add(type.Spoken);
                    textAtis.Add(type.Text);
                }
            }
        }

        if (decodedTrend.Clouds.Count > 0)
        {
            var node = NodeParser.Parse<CloudNode, CloudLayer>(decodedTrend, station);
            voiceAtis.Add(node.VoiceAtis);
            textAtis.Add(node.TextAtis);
        }
    }
}
