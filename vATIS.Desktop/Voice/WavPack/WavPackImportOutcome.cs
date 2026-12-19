// <copyright file="WavPackImportOutcome.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Vatsim.Vatis.Voice.WavPack;

/// <summary>
/// Describes what an import or an update did to the voice pack library.
/// </summary>
public enum WavPackImportOutcome
{
    /// <summary>
    /// A new pack folder was created.
    /// </summary>
    Imported,

    /// <summary>
    /// An identical pack was already in the library and nothing was copied.
    /// </summary>
    Reused,

    /// <summary>
    /// An existing pack with the same <see cref="WavPackManifest.Id"/> was replaced in place.
    /// </summary>
    Updated
}
