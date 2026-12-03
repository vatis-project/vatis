// <copyright file="CloudTypeMeta.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using ReactiveUI.Reactive;

namespace Vatsim.Vatis.Profiles.Models;

/// <summary>
/// Represents metadata for cloud types in the system, with acronym, spoken, and text values.
/// </summary>
/// <param name="Acronym">The cloud type code as reported in the METAR.</param>
/// <param name="Spoken">The wording used in the voice ATIS.</param>
/// <param name="Text">The wording used in the text ATIS.</param>
public record CloudTypeMeta(string Acronym, string Spoken, string Text) : ReactiveRecord
{
    /// <inheritdoc />
    public virtual bool Equals(CloudTypeMeta? other)
    {
        if (other != null)
        {
            return Acronym == other.Acronym && Spoken == other.Spoken && Text == other.Text;
        }

        return false;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(Acronym, Spoken, Text);
    }
}
