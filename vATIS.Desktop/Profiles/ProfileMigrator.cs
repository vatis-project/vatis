// <copyright file="ProfileMigrator.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using Serilog;
using Vatsim.Vatis.Profiles.AtisFormat.Nodes;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.TextToSpeech;

namespace Vatsim.Vatis.Profiles;

/// <summary>
/// Upgrades profiles saved by older versions to the current profile version.
/// </summary>
internal static class ProfileMigrator
{
    // Present weather spoken values that were the default before version 5, where more than the capitalization changed.
    private static readonly Dictionary<string, string> s_version4WeatherDefaults = new()
    {
        { "DS", "Duststorm" },
        { "DU", "Dust" },
        { "FC", "Funnel Cloud" },
        { "PO", "Dust/Sand Whirls" },
        { "UP", "Unidentified Precipitation" },
    };

    /// <summary>
    /// Upgrades a profile to the current version.
    /// </summary>
    /// <param name="profile">The profile to upgrade.</param>
    /// <returns>True if the profile was changed and should be saved.</returns>
    public static bool Migrate(Profile profile)
    {
        var version = profile.Version;
        if (profile.Version < 4)
        {
            UpdateTo4(profile);
        }

        if (profile.Version < 5)
        {
            UpdateTo5(profile);
        }

        // Older profiles stored the TTS voice's display name; it is now the voice id.
        return profile.Version != version || ConvertVoiceNamesToIds(profile);
    }

    private static bool ConvertVoiceNamesToIds(Profile profile)
    {
        var changed = false;
        foreach (var voice in profile.Stations?.Select(s => s.AtisVoice) ?? [])
        {
            var id = VoiceMetaDataExtensions.ConvertLegacyVoiceName(voice.Voice);
            if (id != voice.Voice)
            {
                Log.Information($"Converting voice '{voice.Voice}' to '{id}' in profile {profile.Name}");
                voice.Voice = id;
                changed = true;
            }

            if (voice.AlternatingVoices is not { } alternating)
            {
                continue;
            }

            for (var i = 0; i < alternating.Length; i++)
            {
                var converted = VoiceMetaDataExtensions.ConvertLegacyVoiceName(alternating[i]);
                if (converted != alternating[i])
                {
                    alternating[i] = converted!;
                    changed = true;
                }
            }
        }

        return changed;
    }

    private static void UpdateTo4(Profile profile)
    {
        Log.Information($"Updating profile {profile.Name} to version 4");

        foreach (var preset in profile.Stations?.SelectMany(x => x.Presets) ?? [])
        {
            preset.ExternalGenerator?.MigrateUrl();
        }

        profile.Version = 4;
    }

    private static void UpdateTo5(Profile profile)
    {
        Log.Information($"Updating profile {profile.Name} to version 5");

        var defaults = new PresentWeather().PresentWeatherTypes;
        foreach (var station in profile.Stations ?? [])
        {
            var types = station.AtisFormat.PresentWeather.PresentWeatherTypes;
            foreach (var (key, type) in types.ToList())
            {
                if (defaults.TryGetValue(key, out var current) &&
                    (IsSameText(type.Spoken, current.Spoken) ||
                     IsSameText(type.Spoken, s_version4WeatherDefaults.GetValueOrDefault(key))))
                {
                    types[key] = type with { Spoken = current.Spoken };
                }
            }
        }

        profile.Version = 5;
    }

    private static bool IsSameText(string value, string? other)
    {
        return string.Equals(value, other, StringComparison.OrdinalIgnoreCase);
    }
}
