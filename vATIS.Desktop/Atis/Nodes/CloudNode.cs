// <copyright file="CloudNode.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Profiles.AtisFormat.Nodes;
using Vatsim.Vatis.Weather.Decoder.Entity;
using Vatsim.Vatis.Weather.Extensions;

namespace Vatsim.Vatis.Atis.Nodes;

/// <summary>
/// Represents an ATIS node that provides cloud information.
/// </summary>
public class CloudNode : BaseNode<CloudLayer>
{
    /// <inheritdoc/>
    public override void Parse(DecodedMetar metar)
    {
        Parse(metar.Clouds);
    }

    /// <inheritdoc/>
    public override string ParseTextVariables(CloudLayer node, string? format)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override string ParseVoiceVariables(CloudLayer node, string? format)
    {
        throw new NotImplementedException();
    }

    private static string TypeToString(CloudLayer.CloudType type)
    {
        return type switch
        {
            CloudLayer.CloudType.Cumulonimbus => "CB",
            CloudLayer.CloudType.ToweringCumulus => "TCU",
            CloudLayer.CloudType.CannotMeasure => "///",
            CloudLayer.CloudType.None => "",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, @"Unknown CloudType")
        };
    }

    private static string AmountToString(CloudLayer.CloudAmount amount)
    {
        return amount switch
        {
            CloudLayer.CloudAmount.None => "",
            CloudLayer.CloudAmount.Few => "FEW",
            CloudLayer.CloudAmount.Broken => "BKN",
            CloudLayer.CloudAmount.Scattered => "SCT",
            CloudLayer.CloudAmount.Overcast => "OVC",
            CloudLayer.CloudAmount.VerticalVisibility => "VV",
            CloudLayer.CloudAmount.NoSignificantClouds => "NSC",
            CloudLayer.CloudAmount.NoCloudsDetected => "NCD",
            CloudLayer.CloudAmount.Clear => "CLR",
            CloudLayer.CloudAmount.SkyClear => "SKC",
            _ => throw new ArgumentOutOfRangeException(nameof(amount), amount, @"Unknown CloudAmount")
        };
    }

    private static string AmountToSpoken(CloudLayer.CloudAmount amount)
    {
        return amount switch
        {
            CloudLayer.CloudAmount.Few => "few",
            CloudLayer.CloudAmount.Scattered => "scattered",
            CloudLayer.CloudAmount.Broken => "broken",
            CloudLayer.CloudAmount.Overcast => "overcast",
            _ => "",
        };
    }

    private static bool UsesUndeterminedTemplate(CloudLayer layer)
    {
        return layer.BaseHeight == null && layer.Amount is CloudLayer.CloudAmount.Few
            or CloudLayer.CloudAmount.Scattered or CloudLayer.CloudAmount.Broken or CloudLayer.CloudAmount.Overcast;
    }

    private UndeterminedLayer GetUndeterminedLayer(CloudLayer layer)
    {
        ArgumentNullException.ThrowIfNull(Station);

        return layer.Amount == CloudLayer.CloudAmount.VerticalVisibility
            ? Station.AtisFormat.Clouds.UndeterminedVerticalVisibility
            : Station.AtisFormat.Clouds.UndeterminedLayerAltitude;
    }

    private string ReplaceFeet(string template, CloudLayer layer, string unit)
    {
        ArgumentNullException.ThrowIfNull(Station);

        var value = layer.BaseHeight != null && !Station.AtisFormat.Clouds.ConvertToMetric ? unit : string.Empty;
        return Regex.Replace(template, "{feet}", value, RegexOptions.IgnoreCase);
    }

    private string ConvectiveText(CloudLayer.CloudType type)
    {
        var key = TypeToString(type);
        return Station?.AtisFormat.Clouds.ConvectiveTypesText.GetValueOrDefault(key, key) ?? key;
    }

    private void Parse(List<CloudLayer> cloudLayers)
    {
        ArgumentNullException.ThrowIfNull(Station);

        var voiceAtis = new List<string>();
        var textAtis = new List<string>();

        var ceilingLayer = Station.AtisFormat.GetCeilingLayer(cloudLayers);

        foreach (var layer in cloudLayers)
        {
            voiceAtis.Add(FormatCloudsVoice(layer, ceilingLayer));
            textAtis.Add(FormatCloudsText(layer, ceilingLayer));
        }

        var voiceTemplate = Station.AtisFormat.Clouds.Template.Voice;
        var textTemplate = Station.AtisFormat.Clouds.Template.Text;

        if (voiceTemplate != null)
        {
            VoiceAtis = voiceAtis.Count > 0
                ? Regex.Replace(voiceTemplate, "{clouds}", string.Join(", ", voiceAtis).Trim(',').Trim(' '),
                    RegexOptions.IgnoreCase)
                : string.Empty;
        }

        if (textTemplate != null)
        {
            TextAtis = textAtis.Count > 0
                ? Regex.Replace(textTemplate, "{clouds}",
                    string.Join(Station.AtisFormat.Clouds.TextLayerSeparator, textAtis).Trim(' '),
                    RegexOptions.IgnoreCase)
                : string.Empty;
        }
    }

    private string FormatCloudsText(CloudLayer layer, CloudLayer? ceiling)
    {
        ArgumentNullException.ThrowIfNull(Station);

        if (!Station.IsFaaAtis && layer is
                { Amount: CloudLayer.CloudAmount.None, BaseHeight: null, Type: CloudLayer.CloudType.Cumulonimbus })
        {
            return Station.AtisFormat.Clouds.AutomaticCbDetection.Text ?? "//////CB";
        }

        if (!Station.AtisFormat.Clouds.Types.TryGetValue(AmountToString(layer.Amount), out var value))
        {
            return "";
        }

        var template = value.Text;

        if (UsesUndeterminedTemplate(layer) && Station.AtisFormat.Clouds.Types.TryGetValue("UND", out var undText))
        {
            template = Regex.Replace(undText.Text, "{amount}", AmountToString(layer.Amount), RegexOptions.IgnoreCase);
        }

        if (layer.BaseHeight == null)
        {
            template = Regex.Replace(template, "{altitude}",
                GetUndeterminedLayer(layer).Text,
                RegexOptions.IgnoreCase);
        }
        else
        {
            var height = (int)layer.BaseHeight.ActualValue;

            if (Station.AtisFormat.Clouds.ConvertToMetric)
                height *= 30;
            else if (Station.AtisFormat.Clouds.IsAltitudeInHundreds)
                height *= 100;

            // Match {altitude} or {altitude:N}, where N is the number of digits
            template = Regex.Replace(
                template,
                @"\{altitude(?::(\d+))?\}",
                match =>
                {
                    var minDigits = 3;
                    if (int.TryParse(match.Groups[1].Value, out var specifiedDigits))
                    {
                        minDigits = specifiedDigits;
                    }

                    var padded = height.ToString(new string('0', minDigits));
                    return VariableFormatter.Apply(
                        padded, padded, Station.AtisFormat.Clouds.AltitudeFormat.Text, true);
                },
                RegexOptions.IgnoreCase
            );
        }

        template = ReplaceFeet(template, layer, "feet");

        template = layer.Type != CloudLayer.CloudType.None
            ? Regex.Replace(template, "{convective}", ConvectiveText(layer.Type), RegexOptions.IgnoreCase)
            : Regex.Replace(template, "{convective}", "", RegexOptions.IgnoreCase);

        return Station.AtisFormat.Clouds.IdentifyCeilingLayerTextAtis && layer == ceiling
            ? $"{Station.AtisFormat.Clouds.TextAtisCeilingPrefix?.Trim() ?? "CIG"} {template.Trim().ToUpperInvariant()}"
            : template.Trim().ToUpperInvariant();
    }

    private string FormatCloudsVoice(CloudLayer layer, CloudLayer? ceiling)
    {
        ArgumentNullException.ThrowIfNull(Station);

        if (!Station.IsFaaAtis && layer is
                { Amount: CloudLayer.CloudAmount.None, BaseHeight: null, Type: CloudLayer.CloudType.Cumulonimbus })
        {
            return Station.AtisFormat.Clouds.AutomaticCbDetection.Voice ?? "RADAR DETECTED C-B CLOUDS.";
        }

        if (!Station.AtisFormat.Clouds.Types.TryGetValue(AmountToString(layer.Amount), out var value))
        {
            return "";
        }

        var template = value.Voice;

        if (UsesUndeterminedTemplate(layer) && Station.AtisFormat.Clouds.Types.TryGetValue("UND", out var undVoice))
        {
            template = Regex.Replace(undVoice.Voice, "{amount}", AmountToSpoken(layer.Amount), RegexOptions.IgnoreCase);
        }

        if (layer.BaseHeight == null)
        {
            template = Regex.Replace(template, "{altitude}",
                $" {GetUndeterminedLayer(layer).Voice} ", RegexOptions.IgnoreCase);
        }
        else
        {
            var height = (int)layer.BaseHeight.ActualValue;
            height *= Station.AtisFormat.Clouds.ConvertToMetric ? 30 : 100;
            var altitudeWords = Station.AtisFormat.Clouds.ConvertToMetric && height < 1000
                ? height.ToGroupForm()
                : height.ToWordString();
            var altitudeVoice = VariableFormatter.Apply(
                altitudeWords, height.ToString(), Station.AtisFormat.Clouds.AltitudeFormat.Voice);
            template = Regex.Replace(template, "{altitude}",
                _ => Station.AtisFormat.Clouds.ConvertToMetric
                    ? $" {altitudeVoice} " + " meters "
                    : $" {altitudeVoice} ", RegexOptions.IgnoreCase);
        }

        template = ReplaceFeet(template, layer, "feet");

        template = Regex.Replace(template, "{convective}",
            layer.Type != CloudLayer.CloudType.None
                ? Station.AtisFormat.Clouds.ConvectiveTypes.GetValueOrDefault(TypeToString(layer.Type), "")
                : "", RegexOptions.IgnoreCase);

        return Station.AtisFormat.Clouds.IdentifyCeilingLayer && layer == ceiling
            ? "ceiling " + template.Trim().ToUpperInvariant()
            : template.Trim().ToUpperInvariant();
    }
}
