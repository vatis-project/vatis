// <copyright file="SettingsDialogViewModel.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using ReactiveUI;
using Vatsim.Network;
using Vatsim.Vatis.Config;
using Vatsim.Vatis.Events;
using Vatsim.Vatis.Events.EventBus;
using Vatsim.Vatis.Ui.Common;
using Vatsim.Vatis.Ui.Services;

namespace Vatsim.Vatis.Ui.ViewModels;

/// <summary>
/// Represents the view model for the settings dialog, managing user settings and interaction logic.
/// </summary>
public class SettingsDialogViewModel : ReactiveViewModelBase, IDisposable
{
    private readonly IAppConfig _appConfig;
    private string? _name;
    private string? _userId;
    private string? _password;
    private string? _selectedNetworkRating;
    private ObservableCollection<ComboBoxItemMeta>? _networkRatings;
    private bool _muteOwnAtisUpdateSound;
    private bool _showConditionalChangeNotification;
    private bool _muteSharedAtisUpdateSound;
    private bool _autoFetchAtisLetter;
    private bool _autoFetchDatis;
    private string? _selectedUiScale;
    private ObservableCollection<ComboBoxItemMeta>? _uiScales;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsDialogViewModel"/> class.
    /// </summary>
    /// <param name="appConfig">The application configuration interface providing settings for the view model.</param>
    public SettingsDialogViewModel(IAppConfig appConfig)
    {
        _appConfig = appConfig;

        Name = _appConfig.Name;
        UserId = _appConfig.UserId;
        Password = _appConfig.PasswordDecrypted;
        MuteOwnAtisUpdateSound = _appConfig.MuteOwnAtisUpdateSound;
        ShowConditionalChangeNotification = _appConfig.ShowConditionalChangeNotification;
        MuteSharedAtisUpdateSound = _appConfig.MuteSharedAtisUpdateSound;
        SelectedNetworkRating = _appConfig.NetworkRating.ToString();
        AutoFetchAtisLetter = _appConfig.AutoFetchAtisLetter;
        AutoFetchDatis = _appConfig.AutoFetchDatis;
        SelectedUiScale = UiScaling.ClampPercent(_appConfig.UiScale).ToString(CultureInfo.InvariantCulture);

        UiScales = new ObservableCollection<ComboBoxItemMeta>();
        for (var percent = UiScaling.MinPercent; percent <= UiScaling.MaxPercent; percent += UiScaling.StepPercent)
        {
            UiScales.Add(new ComboBoxItemMeta($"{percent}%", percent.ToString(CultureInfo.InvariantCulture)));
        }

        NetworkRatings =
        [
            new ComboBoxItemMeta("Observer", "OBS"),
            new ComboBoxItemMeta("Student 1", "S1"),
            new ComboBoxItemMeta("Student 2", "S2"),
            new ComboBoxItemMeta("Student 3", "S3"),
            new ComboBoxItemMeta("Controller 1", "C1"),
            new ComboBoxItemMeta("Controller 2", "C2"),
            new ComboBoxItemMeta("Controller 3", "C3"),
            new ComboBoxItemMeta("Instructor 1", "I1"),
            new ComboBoxItemMeta("Instructor 2", "I2"),
            new ComboBoxItemMeta("Instructor 3", "I3"),
            new ComboBoxItemMeta("Supervisor", "SUP"),
            new ComboBoxItemMeta("Administrator", "ADM"),
        ];

        SaveSettingsCommand = ReactiveCommand.Create<ICloseable>(SaveSettings);
    }

    /// <summary>
    /// Gets the command used to save the user settings and close the associated dialog.
    /// </summary>
    public ReactiveCommand<ICloseable, Unit> SaveSettingsCommand { get; }

    /// <summary>
    /// Gets or sets the name associated with the current user configuration.
    /// </summary>
    public string? Name
    {
        get => _name;
        set => this.RaiseAndSetIfChanged(ref _name, value);
    }

    /// <summary>
    /// Gets or sets the user ID.
    /// </summary>
    public string? UserId
    {
        get => _userId;
        set => this.RaiseAndSetIfChanged(ref _userId, value);
    }

    /// <summary>
    /// Gets or sets the decrypted password associated with the settings dialog.
    /// </summary>
    public string? Password
    {
        get => _password;
        set => this.RaiseAndSetIfChanged(ref _password, value);
    }

    /// <summary>
    /// Gets or sets the currently selected network rating in the settings dialog.
    /// </summary>
    public string? SelectedNetworkRating
    {
        get => _selectedNetworkRating;
        set => this.RaiseAndSetIfChanged(ref _selectedNetworkRating, value);
    }

    /// <summary>
    /// Gets or sets the collection of network ratings available for selection.
    /// </summary>
    public ObservableCollection<ComboBoxItemMeta>? NetworkRatings
    {
        get => _networkRatings;
        set => this.RaiseAndSetIfChanged(ref _networkRatings, value);
    }

    /// <summary>
    /// Gets or sets the selected UI scale percentage.
    /// </summary>
    public string? SelectedUiScale
    {
        get => _selectedUiScale;
        set => this.RaiseAndSetIfChanged(ref _selectedUiScale, value);
    }

    /// <summary>
    /// Gets or sets the UI scales available for selection.
    /// </summary>
    public ObservableCollection<ComboBoxItemMeta>? UiScales
    {
        get => _uiScales;
        set => this.RaiseAndSetIfChanged(ref _uiScales, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether notification sounds for the user's own ATIS updates should be muted.
    /// </summary>
    public bool MuteOwnAtisUpdateSound
    {
        get => _muteOwnAtisUpdateSound;
        set => this.RaiseAndSetIfChanged(ref _muteOwnAtisUpdateSound, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether to show a notification when conditional messages are added or removed.
    /// </summary>
    public bool ShowConditionalChangeNotification
    {
        get => _showConditionalChangeNotification;
        set => this.RaiseAndSetIfChanged(ref _showConditionalChangeNotification, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether notification sounds for shared ATIS updates should be muted.
    /// </summary>
    public bool MuteSharedAtisUpdateSound
    {
        get => _muteSharedAtisUpdateSound;
        set => this.RaiseAndSetIfChanged(ref _muteSharedAtisUpdateSound, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether to automatically fetch real-world ATIS letter.
    /// </summary>
    public bool AutoFetchAtisLetter
    {
        get => _autoFetchAtisLetter;
        set => this.RaiseAndSetIfChanged(ref _autoFetchAtisLetter, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether to automatically fetch and populate real-world D-ATIS data.
    /// When enabled, <see cref="AutoFetchAtisLetter"/> is forced on.
    /// </summary>
    public bool AutoFetchDatis
    {
        get
        {
            return _autoFetchDatis;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _autoFetchDatis, value);
            if (value)
            {
                AutoFetchAtisLetter = true;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        SaveSettingsCommand.Dispose();

        GC.SuppressFinalize(this);
    }

    private void SaveSettings(ICloseable window)
    {
        _appConfig.Name = Name ?? "";
        _appConfig.UserId = UserId?.Trim() ?? "";
        _appConfig.PasswordDecrypted = Password?.Trim() ?? "";
        _appConfig.MuteOwnAtisUpdateSound = MuteOwnAtisUpdateSound;
        _appConfig.ShowConditionalChangeNotification = ShowConditionalChangeNotification;
        _appConfig.MuteSharedAtisUpdateSound = MuteSharedAtisUpdateSound;
        _appConfig.AutoFetchAtisLetter = AutoFetchAtisLetter;
        _appConfig.AutoFetchDatis = AutoFetchDatis;

        if (Enum.TryParse(SelectedNetworkRating, out NetworkRating selectedNetworkRating))
        {
            _appConfig.NetworkRating = selectedNetworkRating;
        }

        if (int.TryParse(SelectedUiScale, NumberStyles.Integer, CultureInfo.InvariantCulture, out var uiScale))
        {
            _appConfig.UiScale = UiScaling.ClampPercent(uiScale);
        }

        _appConfig.SaveConfig();
        UiScaling.SetPercent(_appConfig.UiScale);

        EventBus.Instance.Publish(new GeneralSettingsUpdated());

        window.Close();
    }
}
