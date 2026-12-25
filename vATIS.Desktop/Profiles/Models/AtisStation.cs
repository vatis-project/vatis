// <copyright file="AtisStation.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using ReactiveUI;
using Slugify;

namespace Vatsim.Vatis.Profiles.Models;

/// <summary>
/// Represents an ATIS station and its configuration.
/// </summary>
public class AtisStation : ReactiveObject
{
    private List<ContractionMeta> _contractionMetas = [];

    /// <summary>
    /// Gets or sets the unique identifier of the ATIS station.
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Gets or sets the display ordinal.
    /// </summary>
    public int Ordinal { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the ATIS station.
    /// </summary>
    public required string Identifier { get; set; }

    /// <summary>
    /// Gets or sets the name of the ATIS station.
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the type of the ATIS station.
    /// </summary>
    public AtisType AtisType { get; set; }

    /// <summary>
    /// Gets or sets the allowable range of letters used in the ATIS station.
    /// </summary>
    public CodeRangeMeta CodeRange { get; set; } = new('A', 'Z');

    /// <summary>
    /// Gets or sets the format configurations for the ATIS station.
    /// </summary>
    public AtisFormat.AtisFormat AtisFormat { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether NOTAMs should appear before free text in the ATIS message.
    /// </summary>
    public bool NotamsBeforeFreeText { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether airport conditions are included before the free text section in the ATIS message.
    /// </summary>
    public bool AirportConditionsBeforeFreeText { get; set; }

    /// <summary>
    /// Gets or sets the separator placed between static NOTAM definitions. Used exactly as typed.
    /// </summary>
    public string NotamsSeparator { get; set; } = ". ";

    /// <summary>
    /// Gets or sets the separator placed between static airport condition definitions. Used exactly as typed.
    /// </summary>
    public string AirportConditionsSeparator { get; set; } = ". ";

    /// <summary>
    /// Gets or sets the frequency of the ATIS station.
    /// </summary>
    public uint Frequency { get; set; }

    /// <summary>
    /// Gets or sets the IDS Endpoint associated with the ATIS station.
    /// </summary>
    public string? IdsEndpoint { get; set; }

    /// <summary>
    /// Gets or sets an optional custom METAR source URL. May contain an {icao} placeholder.
    /// When empty, or if the source fails, the default VATSIM METAR source is used.
    /// </summary>
    public string? CustomMetarUrl { get; set; }

    /// <summary>
    /// Gets or sets the polling interval in seconds for this station's custom METAR URL. Zero or less uses the
    /// default interval. Only applies when <see cref="CustomMetarUrl"/> is set; the default VATSIM source always
    /// polls at its fixed interval.
    /// </summary>
    public int MetarPollingIntervalSeconds { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether decimal terminology should be used in the ATIS station.
    /// </summary>
    public bool UseDecimalTerminology { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the ATIS letter should be randomized within the code range when
    /// connecting.
    /// </summary>
    public bool RandomizeAtisLetterOnConnect { get; set; }

    /// <summary>
    /// Gets or sets how this station's letter is linked to the departure/arrival station at the same airport.
    /// Only set through the profile file.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AtisLetterLinkMeta? LetterLink { get; set; }

    /// <summary>
    /// Gets or sets the metadata related to the ATIS voice configuration.
    /// </summary>
    public AtisVoiceMeta AtisVoice { get; set; } = new();

    /// <summary>
    /// Gets or sets the collection of ATIS presets associated with the station.
    /// </summary>
    public List<AtisPreset> Presets { get; set; } = [];

    /// <summary>
    /// Gets or sets the list of contraction metadata associated with the ATIS station.
    /// </summary>
    public List<ContractionMeta> Contractions
    {
        get
        {
            return _contractionMetas;
        }

        set
        {
            _contractionMetas = [];
            foreach (var contractionMeta in value)
            {
                if (string.IsNullOrEmpty(contractionMeta.VariableName) && !string.IsNullOrEmpty(contractionMeta.Text))
                {
                    var slug = new SlugHelper().GenerateSlug(contractionMeta.Text);
                    slug = slug.Replace("-", "_").ToUpperInvariant();
                    contractionMeta.VariableName = slug;
                }

                _contractionMetas.Add(contractionMeta);
            }
        }
    }

    /// <summary>
    /// Gets or sets the list of regular expression patterns matched against the ATIS text.
    /// </summary>
    public List<PatternMeta> Patterns { get; set; } = [];

    /// <summary>
    /// Gets or sets the list of static definitions that describe airport-specific conditions for the ATIS station.
    /// </summary>
    public List<StaticDefinition> AirportConditionDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the collection of static NOTAM (Notice to Airmen) definitions.
    /// </summary>
    public List<StaticDefinition> NotamDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the list of text replacement rules applied to D-ATIS data for this station.
    /// </summary>
    public List<DatisTextReplacement> DatisTextReplacements { get; set; } = [];

    /// <summary>
    /// Gets or sets text to prepend to D-ATIS airport conditions.
    /// </summary>
    public string DatisPrependAirportConditions { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets text to append to D-ATIS airport conditions.
    /// </summary>
    public string DatisAppendAirportConditions { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets text to prepend to D-ATIS NOTAMs.
    /// </summary>
    public string DatisPrependNotams { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets text to append to D-ATIS NOTAMs.
    /// </summary>
    public string DatisAppendNotams { get; set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the ATIS station is an FAA ATIS station.
    /// </summary>
    [JsonIgnore]
    public bool IsFaaAtis => Identifier.StartsWith('K') || Identifier.StartsWith('P');

    /// <summary>
    /// Gets or sets the textual broadcast content of the ATIS station.
    /// </summary>
    [JsonIgnore]
    public string? TextAtis { get; set; }

    /// <summary>
    /// Gets the static airport conditions and NOTAMs the user turned on by hand, so they are included even when their
    /// conditions are not met. Not saved with the profile, so it clears when the app restarts.
    /// </summary>
    [JsonIgnore]
    public HashSet<StaticDefinition> ForcedDefinitions { get; } = [];

    /// <summary>
    /// Gets the positions the user set by hand for static airport conditions and NOTAMs, used in place of their
    /// ordinals. Not saved with the profile, so it clears when the app restarts.
    /// </summary>
    [JsonIgnore]
    public Dictionary<StaticDefinition, int> OrdinalOverrides { get; } = [];

    /// <summary>
    /// Gets the static airport conditions and NOTAMs the user turned off by hand, so they are left out of the ATIS.
    /// Not saved with the profile, so it clears when the app restarts.
    /// </summary>
    [JsonIgnore]
    public HashSet<StaticDefinition> HiddenDefinitions { get; } = [];

    /// <summary>
    /// Gets or sets the current ATIS letter for the station.
    /// </summary>
    [JsonIgnore]
    public char AtisLetter { get; set; }

    /// <summary>
    /// Gets or sets the ATIS frequency of the station.
    /// </summary>
    /// <remarks>
    /// This property is marked as obsolete. Use <see cref="Frequency"/> instead.
    /// </remarks>
    [Obsolete("Use 'Frequency' instead")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public uint AtisFrequency
    {
        get => 0;
        set => Frequency = value < 100000000 ? (value + 100000) * 1000 : value;
    }

    /// <summary>
    /// Gets or sets the observation time of the ATIS station.
    /// </summary>
    /// <remarks>
    /// This property is marked as obsolete. Use <see cref="AtisFormat"/> instead.
    /// </remarks>
    [Obsolete("Use 'AtisFormat' instead")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LegacyObservationTime? ObservationTime
    {
        get
        {
            return null;
        }

        set
        {
            if (value is not null)
            {
                AtisFormat.ObservationTime.StandardUpdateTime = [value.Time];
            }
        }
    }

    /// <summary>
    /// Gets or sets the magnetic variation for the ATIS station.
    /// </summary>
    /// <remarks>
    /// This property is obsolete; use <see cref="AtisFormat"/> instead.
    /// </remarks>
    [Obsolete("Use 'AtisFormat' instead")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LegacyMagneticVariation? MagneticVariation
    {
        get
        {
            return null;
        }

        set
        {
            if (value is not null)
            {
                AtisFormat.SurfaceWind.MagneticVariation.Enabled = value.Enabled;
                AtisFormat.SurfaceWind.MagneticVariation.MagneticDegrees = value.MagneticDegrees;
            }
        }
    }

    /// <summary>
    /// Gets or sets the legacy transition levels for the ATIS station.
    /// </summary>
    /// <remarks>
    /// This property is marked as obsolete. Use <see cref="AtisFormat"/> instead.
    /// </remarks>
    [Obsolete("Use 'AtisFormat' instead")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<LegacyTransitionLevel>? TransitionLevels { get; set; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return AtisType != AtisType.Combined
            ? $"{Name} ({Identifier}) {AtisType}"
            : $"{Name} ({Identifier})";
    }

    /// <summary>
    /// Creates a deep copy of the current <see cref="AtisStation"/> instance.
    /// </summary>
    /// <returns>A new <see cref="AtisStation"/> instance that is a deep copy of the current instance.</returns>
    public AtisStation Clone()
    {
        return new AtisStation
        {
            Id = Guid.NewGuid().ToString(),
            Identifier = Identifier,
            Name = Name,
            AtisType = AtisType,
            CodeRange = CodeRange,
            AtisFormat = AtisFormat.Clone(),
            NotamsBeforeFreeText = NotamsBeforeFreeText,
            AirportConditionsBeforeFreeText = AirportConditionsBeforeFreeText,
            NotamsSeparator = NotamsSeparator,
            AirportConditionsSeparator = AirportConditionsSeparator,
            Frequency = Frequency,
            IdsEndpoint = IdsEndpoint,
            CustomMetarUrl = CustomMetarUrl,
            MetarPollingIntervalSeconds = MetarPollingIntervalSeconds,
            UseDecimalTerminology = UseDecimalTerminology,
            RandomizeAtisLetterOnConnect = RandomizeAtisLetterOnConnect,
            LetterLink = LetterLink is null ? null : new AtisLetterLinkMeta { Enabled = LetterLink.Enabled, Offset = LetterLink.Offset },
            AtisVoice = AtisVoice.Clone(),
            Presets = Presets.Select(x => x.Clone()).ToList(),
            Contractions = Contractions.Select(x => x.Clone()).ToList(),
            Patterns = Patterns.Select(x => x.Clone()).ToList(),
            AirportConditionDefinitions = AirportConditionDefinitions.Select(x => x.Clone()).ToList(),
            NotamDefinitions = NotamDefinitions.Select(x => x.Clone()).ToList(),
            DatisTextReplacements = DatisTextReplacements.Select(x => x.Clone()).ToList(),
            DatisPrependAirportConditions = DatisPrependAirportConditions,
            DatisAppendAirportConditions = DatisAppendAirportConditions,
            DatisPrependNotams = DatisPrependNotams,
            DatisAppendNotams = DatisAppendNotams,
        };
    }

    /// <summary>
    /// Represents a legacy configuration for transition levels.
    /// </summary>
    /// <remarks>This property is obsolete.</remarks>
    [Obsolete]
    public class LegacyTransitionLevel
    {
        /// <summary>
        /// Gets or sets the lower boundary of the legacy transition level.
        /// </summary>
        public int Low { get; set; }

        /// <summary>
        /// Gets or sets the high altitude value.
        /// </summary>
        public int High { get; set; }

        /// <summary>
        /// Gets or sets the altitude value for the legacy transition level.
        /// </summary>
        public int Altitude { get; set; }
    }

    /// <summary>
    /// Represents the legacy magnetic variation settings.
    /// </summary>
    /// <remarks>This property is obsolete.</remarks>
    [Obsolete]
    public class LegacyMagneticVariation
    {
        /// <summary>
        /// Gets or sets a value indicating whether the variation is enabled.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Gets or sets the magnetic degrees for magnetic variation.
        /// </summary>
        public int MagneticDegrees { get; set; }
    }

    /// <summary>
    /// Represents the legacy observation time settings.
    /// </summary>
    /// <remarks>This property is obsolete.</remarks>
    [Obsolete]
    public class LegacyObservationTime
    {
        /// <summary>
        /// Gets or sets a value indicating whether this feature is enabled.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Gets or sets the time for the legacy observation settings.
        /// </summary>
        public int Time { get; set; }
    }
}
