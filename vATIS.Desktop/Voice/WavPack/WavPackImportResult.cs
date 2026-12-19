// <copyright file="WavPackImportResult.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Vatsim.Vatis.Voice.WavPack;

/// <summary>
/// The pack a voice pack import produced, and what the import did to the library.
/// </summary>
/// <param name="Pack">The pack in the library.</param>
/// <param name="Report">The import report, or <c>null</c> when nothing was imported.</param>
/// <param name="Outcome">What the import did.</param>
public record WavPackImportResult(WavPackInfo Pack, WavPackImportReport? Report, WavPackImportOutcome Outcome);
