// <copyright file="TrendFormatSerializationTests.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Text.Json;
using Vatsim.Vatis.Profiles.AtisFormat;
using Vatsim.Vatis.Profiles.AtisFormat.Nodes;
using Xunit;

namespace Vatsim.Vatis.Tests.Profiles;

public class TrendFormatSerializationTests
{
    private static readonly JsonSerializerOptions s_options = SourceGenerationContext.NewDefault.Options;

    [Fact]
    public void TrendOverrides_RoundTripThroughJson()
    {
        var trend = new Trend
        {
            SurfaceWind = new SurfaceWind
            {
                Standard = new BaseFormat { Template = new Template { Text = "{wind_dir}/{wind_spd}KT" } },
            },
            Clouds = new Clouds { Template = new Template { Text = "CLD {clouds}" } },
            PresentWeather = new PresentWeather(),
            Visibility = new Visibility { Template = new Template { Text = "VISX {visibility}" } },
        };
        trend.Clouds.Types["FEW"] = new CloudType("FEW{altitude} FT", "few clouds");
        trend.PresentWeather.PresentWeatherTypes["SHRA"] = new PresentWeather.WeatherDescriptorType("SHRA-T", "shra trend");

        var json = JsonSerializer.Serialize(trend, s_options);
        Assert.Contains("\"surfaceWind\"", json);
        Assert.Contains("CLD {clouds}", json);

        var loaded = JsonSerializer.Deserialize<Trend>(json, s_options)!;
        Assert.Equal("{wind_dir}/{wind_spd}KT", loaded.SurfaceWind!.Standard.Template.Text);
        Assert.Equal("CLD {clouds}", loaded.Clouds!.Template.Text);
        Assert.Equal("FEW{altitude} FT", loaded.Clouds.Types["FEW"].Text);
        Assert.Equal("SHRA-T", loaded.PresentWeather!.PresentWeatherTypes["SHRA"].Text);
        Assert.Equal("VISX {visibility}", loaded.Visibility!.Template.Text);
    }

    [Fact]
    public void TrendOverrides_AreOmittedWhenNotSet()
    {
        var json = JsonSerializer.Serialize(new Trend(), s_options);
        Assert.DoesNotContain("\"surfaceWind\"", json);
        Assert.DoesNotContain("\"visibility\"", json);
        Assert.DoesNotContain("\"presentWeather\"", json);
        Assert.DoesNotContain("\"clouds\"", json);
    }

    [Fact]
    public void Trend_CloneCopiesOverrides()
    {
        var trend = new Trend
        {
            SurfaceWind = new SurfaceWind(),
            Clouds = new Clouds(),
        };
        var clone = trend.Clone();
        Assert.NotNull(clone.SurfaceWind);
        Assert.NotNull(clone.Clouds);
        Assert.NotSame(trend.SurfaceWind, clone.SurfaceWind);
        Assert.NotSame(trend.Clouds, clone.Clouds);
    }
}
