// <copyright file="AtisTime.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Vatsim.Vatis.Profiles.AtisFormat.Nodes;

/// <summary>
/// Represents the ATIS issue time component of the ATIS format.
/// </summary>
public class AtisTime : BaseFormat
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AtisTime"/> class.
    /// </summary>
    public AtisTime()
    {
        Template = new Template { Text = "{time}Z", Voice = "{time} ZULU", };
    }

    /// <summary>
    /// Creates a new instance of <see cref="AtisTime"/> that is a copy of the current instance.
    /// </summary>
    /// <returns>A new <see cref="AtisTime"/> instance that is a copy of this instance.</returns>
    public AtisTime Clone()
    {
        return (AtisTime)MemberwiseClone();
    }
}
