// <copyright file="WavPackResult.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Collections.Generic;

namespace Vatsim.Vatis.Voice.WavPack;

/// <summary>
/// The result of stitching a voice pack.
/// </summary>
/// <param name="Pcm">The PCM audio, or null if tokens were missing.</param>
/// <param name="MissingTokens">Tokens in the text that have no clip in the pack.</param>
public record WavPackResult(byte[]? Pcm, IReadOnlyList<string> MissingTokens);
