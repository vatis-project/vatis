// <copyright file="WavPackUpdateInfo.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Text.Json.Serialization;

namespace Vatsim.Vatis.Voice.WavPack;

/// <summary>
/// Describes a voice pack's latest version, without the pack's clip map. A facility publishes this as a small
/// document at <see cref="WavPackManifest.UpdateUrl"/> so checking for an update costs one tiny download rather than
/// the whole manifest.
/// </summary>
public class WavPackUpdateInfo
{
    /// <summary>
    /// Gets or sets the stable identity of the pack.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the display name of the pack.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the update serial of the pack. Bump it whenever the pack changes.
    /// </summary>
    [JsonPropertyName("updateSerial")]
    public int? UpdateSerial { get; set; }

    /// <summary>
    /// Gets or sets the URL of a zip archive of the pack, downloaded when <see cref="UpdateSerial"/> is newer.
    /// </summary>
    [JsonPropertyName("updateZipUrl")]
    public string? UpdateZipUrl { get; set; }

    /// <summary>
    /// Gets or sets the URL of the pack's full <c>manifest.json</c>, used when there is no archive and the clips are
    /// downloaded individually.
    /// </summary>
    [JsonPropertyName("manifestUrl")]
    public string? ManifestUrl { get; set; }
}
