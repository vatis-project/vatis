// <copyright file="MiniWindowDesignData.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Collections.ObjectModel;
using Vatsim.Vatis.Networking;
using Vatsim.Vatis.Profiles.Models;

namespace Vatsim.Vatis.Ui.ViewModels;

/// <summary>
/// Provides example data for the mini-window in the XAML previewer.
/// </summary>
public static class MiniWindowDesignData
{
    /// <summary>
    /// Gets a view model with a few connected example stations.
    /// </summary>
    public static MiniWindowViewModel ViewModel => new(null!, null!)
    {
        FilteredStations = new ReadOnlyObservableCollection<AtisStationViewModel>(
        [
            Station("KLAX", 'C', "1853Z", "A2992", "25012KT"),
            Station("KSAN", 'K', "1851Z", "A2994", "28008KT"),
            Station("KLAS", 'R', "1856Z", "A2987", "19015G24KT"),
        ]),
    };

    private static AtisStationViewModel Station(string identifier, char letter, string time, string altimeter,
        string wind)
    {
        return new AtisStationViewModel(new AtisStation { Identifier = identifier, Name = identifier })
        {
            TabText = identifier,
            AtisLetter = letter,
            ObservationTime = time,
            Altimeter = altimeter,
            Wind = wind,
            NetworkConnectionStatus = NetworkConnectionStatus.Connected,
        };
    }
}
