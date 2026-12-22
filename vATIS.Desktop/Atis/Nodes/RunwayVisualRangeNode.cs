// <copyright file="RunwayVisualRangeNode.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Weather.Decoder.Entity;

namespace Vatsim.Vatis.Atis.Nodes;

/// <summary>
/// Represents an ATIS node that provides runway visual range information.
/// </summary>
public class RunwayVisualRangeNode : BaseNode<RunwayVisualRange>
{
    /// <inheritdoc/>
    public override void Parse(DecodedMetar metar)
    {
        Parse(metar.RunwaysVisualRange);
    }

    /// <inheritdoc/>
    public override string ParseTextVariables(RunwayVisualRange value, string? format)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override string ParseVoiceVariables(RunwayVisualRange node, string? format)
    {
        throw new NotImplementedException();
    }

    private static string Fill(string phrase, string? value = null, string? min = null, string? max = null)
    {
        return phrase
            .Replace("{value}", value, StringComparison.OrdinalIgnoreCase)
            .Replace("{min}", min, StringComparison.OrdinalIgnoreCase)
            .Replace("{max}", max, StringComparison.OrdinalIgnoreCase);
    }

    private void Parse(List<RunwayVisualRange> runwayVisualRanges)
    {
        var tts = new List<string>();
        var acars = new List<string>();

        foreach (var rvr in runwayVisualRanges)
        {
            var result = new List<string>();

            if (rvr.RawValue == null)
            {
                continue;
            }

            var match = Regex.Match(rvr.RawValue,
                @"^R([0-3]{1}\d{1})(L|C|R)?\/(M|P)?(\d{4})(V|VP)?(\d{4})?(FT)?(?:\/?(U|D|N))?$");

            if (!match.Success)
            {
                continue;
            }

            var tendencyGroup = match.Groups[8];
            var acarsValue = rvr.RawValue;
            if (tendencyGroup.Success && Station != null)
            {
                var tendencyText = Station.AtisFormat.RunwayVisualRange.TendencyText
                    .GetValueOrDefault(tendencyGroup.Value, tendencyGroup.Value);
                acarsValue = acarsValue[..tendencyGroup.Index] + tendencyText;
            }

            acars.Add(acarsValue);

            var rwyNumber = match.Groups[1].Value;

            var format = Station?.AtisFormat.RunwayVisualRange ?? new Profiles.AtisFormat.Nodes.RunwayVisualRange();
            var rwyDesignator = match.Groups[2].Value switch
            {
                "L" => "left",
                "R" => "right",
                "C" => "center",
                _ => ""
            };

            switch (match.Groups[5].Value)
            {
                case "V":
                {
                    var minVis = int.Parse(match.Groups[4].Value);
                    var maxVis = int.Parse(match.Groups[6].Value);

                    result.Add(Fill(
                        format.GetVoicePhrase(match.Groups[3].Value == "M" ? "Variable, less than" : "Variable"),
                        min: minVis.ToGroupForm(),
                        max: maxVis.ToGroupForm()));
                    break;
                }

                case "VP":
                {
                    var minVis = int.Parse(match.Groups[4].Value);
                    var maxVis = int.Parse(match.Groups[6].Value);

                    result.Add(Fill(
                        format.GetVoicePhrase(match.Groups[3].Value == "M"
                            ? "Variable, less than to greater than"
                            : "Variable to greater than"),
                        min: minVis.ToGroupForm(),
                        max: maxVis.ToGroupForm()));
                    break;
                }

                default:
                {
                    var vis = int.Parse(match.Groups[4].Value);

                    switch (match.Groups[3].Value)
                    {
                        case "M":
                            result.Add(Fill(format.GetVoicePhrase("Less than"), value: vis.ToGroupForm()));
                            break;
                        case "P":
                            result.Add(Fill(format.GetVoicePhrase("More than"), value: vis.ToGroupForm()));
                            break;
                        default:
                            result.Add(vis.ToGroupForm());
                            break;
                    }

                    break;
                }
            }

            var tendency = match.Groups[8].Value switch
            {
                "N" => Station?.AtisFormat.RunwayVisualRange.NeutralTendency,
                "U" => Station?.AtisFormat.RunwayVisualRange.GoingUpTendency,
                "D" => Station?.AtisFormat.RunwayVisualRange.GoingDownTendency,
                _ => ""
            };

            if (!string.IsNullOrEmpty(tendency))
            {
                result.Add(tendency);
            }

            var spokenText = Station?.AtisFormat.RunwayVisualRange.SpokenText;
            var runway = $"Runway {rwyNumber.ToSerialFormat()} {rwyDesignator}";
            var values = string.Join(" ", result);
            var sentence = string.Join(" ", new[] { runway, spokenText, values }.Where(x => !string.IsNullOrWhiteSpace(x)));
            tts.Add($"{sentence}.");
        }

        var voiceText = string.Join(" ", tts).TrimEnd('.');
        var textText = string.Join(" ", acars);

        var voiceTemplate = Station?.AtisFormat.RunwayVisualRange.Template.Voice;
        var textTemplate = Station?.AtisFormat.RunwayVisualRange.Template.Text;

        TextAtis = textTemplate != null && acars.Count > 0
            ? Regex.Replace(textTemplate, "{rvr}", textText, RegexOptions.IgnoreCase)
            : textText;

        VoiceAtis = voiceTemplate != null && tts.Count > 0
            ? Regex.Replace(voiceTemplate, "{rvr}", voiceText, RegexOptions.IgnoreCase)
            : voiceText;
    }
}
