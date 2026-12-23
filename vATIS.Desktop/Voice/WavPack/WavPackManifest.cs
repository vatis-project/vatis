// <copyright file="WavPackManifest.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Vatsim.Vatis.Voice.WavPack;

/// <summary>
/// Describes a voice pack: a mapping of spoken tokens to WAV files in the pack folder.
/// </summary>
public class WavPackManifest
{
    /// <summary>
    /// Gets or sets the display name of the pack.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the stable identity of the pack.
    /// </summary>
    /// <remarks>
    /// When set, importing or updating a pack carrying the same id replaces the existing pack in place instead of
    /// creating a new one, so stations pointing at the pack keep working and the pack list does not grow a
    /// "name (2)" duplicate. Leave it unset for one-off packs.
    /// </remarks>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the URL checked for updates: either a small <see cref="WavPackUpdateInfo"/> document or the pack's
    /// full <c>manifest.json</c>.
    /// </summary>
    /// <remarks>
    /// Never point this at an archive. A large pack should publish a tiny update document here and keep the full
    /// manifest inside the pack, so checking costs one small download. A document carrying a <c>clips</c> member is
    /// treated as the full manifest, with clip paths resolved relative to it.
    /// </remarks>
    [JsonPropertyName("updateUrl")]
    public string? UpdateUrl { get; set; }

    /// <summary>
    /// Gets or sets the URL of a zip archive of the pack, downloaded when <see cref="UpdateUrl"/> reports a newer
    /// serial.
    /// </summary>
    /// <remarks>
    /// Without this the pack's clips are downloaded individually, resolved against <see cref="UpdateUrl"/>. The
    /// archive must contain a <c>manifest.json</c>, at the root or inside a single top-level folder.
    /// </remarks>
    [JsonPropertyName("updateZipUrl")]
    public string? UpdateZipUrl { get; set; }

    /// <summary>
    /// Gets or sets the update serial of the pack. Bump it whenever the pack changes.
    /// </summary>
    [JsonPropertyName("updateSerial")]
    public int? UpdateSerial { get; set; }

    /// <summary>
    /// Gets or sets a hash of the pack's clips and settings, used to recognise an identical pack when it is imported again.
    /// </summary>
    [JsonPropertyName("contentHash")]
    public string? ContentHash { get; set; }

    /// <summary>
    /// Gets or sets the silence, in milliseconds, inserted between words.
    /// </summary>
    [JsonPropertyName("gapMs")]
    public int GapMs { get; set; } = 60;

    /// <summary>
    /// Gets or sets the silence, in milliseconds, inserted for punctuation (",", ".", ":", "!", "?").
    /// </summary>
    [JsonPropertyName("pauseMs")]
    public Dictionary<string, int> PauseMs { get; set; } = new()
    {
        [","] = 250, ["."] = 500, [":"] = 250, ["!"] = 500, ["?"] = 500
    };

    /// <summary>
    /// Gets or sets the mapping of spoken token (e.g. "ALFA", "ONE") to a WAV path relative to the pack folder.
    /// </summary>
    [JsonPropertyName("clips")]
    public Dictionary<string, string> Clips { get; set; } = new();
}
