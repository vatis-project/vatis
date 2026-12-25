// <copyright file="AppConfiguration.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Vatsim.Vatis.Config;

/// <summary>
/// Represents the configuration settings for the application, including various service URLs.
/// </summary>
/// <param name="AtisHubUrl">The URL of the ATIS hub.</param>
/// <param name="DigitalAtisApiUrl">The URL of the digital ATIS API.</param>
/// <param name="NavDataUrl">The URL of the navigation data.</param>
/// <param name="TextToSpeechUrl">The URL of the text-to-speech service.</param>
/// <param name="VatsimStatusUrl">The URL of the VATSIM status feed.</param>
/// <param name="VersionUrl">The URL used to check the client version.</param>
/// <param name="VoiceListUrl">The URL of the list of available voices.</param>
public record AppConfiguration(
    string AtisHubUrl,
    string DigitalAtisApiUrl,
    string NavDataUrl,
    string TextToSpeechUrl,
    string VatsimStatusUrl,
    string VersionUrl,
    string VoiceListUrl);
