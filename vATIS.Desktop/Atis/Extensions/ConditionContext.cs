// <copyright file="ConditionContext.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using Vatsim.Vatis.Profiles.AtisFormat;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Weather.Decoder.Entity;

namespace Vatsim.Vatis.Atis.Extensions;

/// <summary>
/// Everything a <see cref="ConditionExpression"/> can look at.
/// </summary>
/// <param name="OnlineCallsigns">The online controller callsigns, or null when unknown. Unknown is treated as nobody
/// online.</param>
/// <param name="Metar">The decoded METAR, or null when none is available.</param>
/// <param name="AtisFormat">The station format, which decides which cloud layers count as a ceiling. Weather terms
/// cannot be answered without it.</param>
/// <param name="UtcNow">The current time in UTC, or null to use the system clock.</param>
/// <param name="Runways">The runways in use, or null when none are known.</param>
public sealed record ConditionContext(
    IReadOnlyCollection<string>? OnlineCallsigns = null,
    DecodedMetar? Metar = null,
    AtisFormat? AtisFormat = null,
    DateTime? UtcNow = null,
    ActiveRunways? Runways = null);
