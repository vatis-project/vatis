using Vatsim.Vatis.Atis.Nodes;
using Vatsim.Vatis.Profiles.AtisFormat;
using Vatsim.Vatis.Profiles.AtisFormat.Nodes;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Weather.Decoder;
using Xunit;

namespace Vatsim.Vatis.Tests.Atis.Nodes;

public class TrendNodeTests
{
    private const string NosigMetar = "EKBI 021520Z 24010KT 9999 NSC 12/08 Q1015 NOSIG";
    private const string NoTrendMetar = "EKBI 021520Z 24010KT 9999 NSC 12/08 Q1015";
    private const string TempoMetar = "EKCH 221150Z 27016KT 9999 FEW020 12/08 Q1003 TEMPO 27016KT FEW020";

    private static TrendNode Parse(string metar, AtisStation? station = null)
    {
        var node = new TrendNode
        {
            Station = station ?? new AtisStation { Identifier = "EKBI", Name = "EKBI" },
        };
        node.Parse(new MetarDecoder().ParseNotStrict(metar));
        return node;
    }

    [Fact]
    public void Nosig_UsesDefaultTemplates()
    {
        var node = Parse(NosigMetar);
        Assert.Equal("NOSIG", node.TextAtis);
        Assert.Equal("TREND, No Significant Changes", node.VoiceAtis);
    }

    [Fact]
    public void Nosig_UsesConfiguredTemplates()
    {
        var station = new AtisStation { Identifier = "EKBI", Name = "EKBI" };
        station.AtisFormat.Trend.TemplateText = "TREND {Trend}";
        station.AtisFormat.Trend.TemplateVoice = "Forecast: {trend}";

        var node = Parse(NosigMetar, station);
        Assert.Equal("TREND NOSIG", node.TextAtis);
        Assert.Equal("Forecast: No Significant Changes", node.VoiceAtis);
    }

    [Fact]
    public void Nosig_VoiceTemplateWithoutPrefixOmitsTrendWord()
    {
        var station = new AtisStation { Identifier = "EKBI", Name = "EKBI" };
        station.AtisFormat.Trend.TemplateVoice = "{Trend}";

        var node = Parse(NosigMetar, station);
        Assert.Equal("No Significant Changes", node.VoiceAtis);
    }

    [Fact]
    public void NoTrend_IgnoresTemplates()
    {
        var station = new AtisStation { Identifier = "EKBI", Name = "EKBI" };
        station.AtisFormat.Trend.NotAvailableText = "NO TREND";
        station.AtisFormat.Trend.NotAvailableVoice = "Trend not available";

        var node = Parse(NoTrendMetar, station);
        Assert.Equal("NO TREND", node.TextAtis);
        Assert.Equal("Trend not available", node.VoiceAtis);
    }

    [Fact]
    public void Tempo_UsesPrevailingFormatsWithoutOverrides()
    {
        var node = Parse(TempoMetar);
        Assert.Equal("TEMPO 27016KT FEW020", node.TextAtis);
    }

    [Fact]
    public void Tempo_UsesCustomWindFormat()
    {
        var station = new AtisStation { Identifier = "EKCH", Name = "EKCH" };
        station.AtisFormat.Trend.SurfaceWind = new SurfaceWind
        {
            Standard = new BaseFormat
            {
                Template = new Template { Text = "{wind_dir}/{wind_spd}KT", Voice = "WIND {wind_dir} AT {wind_spd}" },
            },
        };

        var node = Parse(TempoMetar, station);
        Assert.Contains("270/16KT", node.TextAtis);
        Assert.DoesNotContain("27016KT", node.TextAtis);
    }

    [Fact]
    public void Tempo_WindOverrideDoesNotChangePrevailingFormat()
    {
        var station = new AtisStation { Identifier = "EKCH", Name = "EKCH" };
        station.AtisFormat.Trend.SurfaceWind = new SurfaceWind
        {
            Standard = new BaseFormat
            {
                Template = new Template { Text = "{wind_dir}/{wind_spd}KT" },
            },
        };

        Parse(TempoMetar, station);
        Assert.Equal("{wind_dir}{wind_spd}KT", station.AtisFormat.SurfaceWind.Standard.Template.Text);
    }

    [Fact]
    public void Tempo_UsesCustomCloudFormat()
    {
        var station = new AtisStation { Identifier = "EKCH", Name = "EKCH" };
        station.AtisFormat.Trend.Clouds = new Clouds
        {
            Template = new Template { Text = "CLD {clouds}" },
        };
        station.AtisFormat.Trend.Clouds.Types["FEW"] = new CloudType("FEW{altitude} FT", "few clouds");

        var node = Parse(TempoMetar, station);
        Assert.Contains("CLD FEW020 FT", node.TextAtis);
    }

    [Fact]
    public void Tempo_UsesCustomPresentWeatherFormat()
    {
        var station = new AtisStation { Identifier = "EKCH", Name = "EKCH" };
        station.AtisFormat.Trend.PresentWeather = new PresentWeather();
        station.AtisFormat.Trend.PresentWeather.PresentWeatherTypes["SHRA"] =
            new PresentWeather.WeatherDescriptorType("SHRA-T", "shra trend");

        var node = Parse("EKCH 221150Z 27016KT 9999 FEW020 12/08 Q1003 TEMPO 4000 SHRA", station);
        Assert.Contains("SHRA-T", node.TextAtis);
    }

    [Fact]
    public void Tempo_UsesCustomVisibilityFormat()
    {
        var station = new AtisStation { Identifier = "EKCH", Name = "EKCH" };
        station.AtisFormat.Trend.Visibility = new Visibility
        {
            Template = new Template { Text = "VISX {visibility}" },
        };

        var node = Parse("EKCH 221150Z 27016KT 9999 FEW020 12/08 Q1003 TEMPO 4000", station);
        Assert.Contains("VISX", node.TextAtis);
    }
}
