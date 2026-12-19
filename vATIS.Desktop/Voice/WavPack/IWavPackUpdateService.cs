// <copyright file="IWavPackUpdateService.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Collections.Generic;
using System.Threading.Tasks;

namespace Vatsim.Vatis.Voice.WavPack;

/// <summary>
/// Updates voice packs from the update URL in their manifest, the way profiles update from their own update URL.
/// </summary>
public interface IWavPackUpdateService
{
    /// <summary>
    /// Checks every library pack that declares an <see cref="WavPackManifest.UpdateUrl"/> and replaces the ones whose
    /// remote <see cref="WavPackUpdateInfo.UpdateSerial"/> is newer. Packs are updated in place, so the folder, the id
    /// and the name stay the same and stations keep pointing at them. The pack is downloaded from the update
    /// document's <see cref="WavPackUpdateInfo.UpdateZipUrl"/> when set, and from the individual clips otherwise.
    /// </summary>
    /// <returns>A line per pack that was updated or failed, for showing to the user.</returns>
    public Task<IReadOnlyList<string>> CheckForUpdates();
}
