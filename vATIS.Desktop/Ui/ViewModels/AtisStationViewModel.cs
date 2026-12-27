// <copyright file="AtisStationViewModel.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AsyncAwaitBestPractices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Notifications;
using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using DynamicData;
using DynamicData.Binding;
using Microsoft.AspNetCore.SignalR;
using ReactiveUI;
using Serilog;
using Vatsim.Vatis.Atis;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Config;
using Vatsim.Vatis.Container.Factory;
using Vatsim.Vatis.Events;
using Vatsim.Vatis.Events.EventBus;
using Vatsim.Vatis.Events.WebSocket;
using Vatsim.Vatis.NavData;
using Vatsim.Vatis.Networking;
using Vatsim.Vatis.Networking.AtisHub;
using Vatsim.Vatis.Networking.AtisHub.Dto;
using Vatsim.Vatis.Networking.Vatsim;
using Vatsim.Vatis.Profiles;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Sessions;
using Vatsim.Vatis.Ui.Common;
using Vatsim.Vatis.Ui.Dialogs.MessageBox;
using Vatsim.Vatis.Ui.Models;
using Vatsim.Vatis.Ui.Services.Websocket;
using Vatsim.Vatis.Ui.Services.Websocket.Messages;
using Vatsim.Vatis.Voice.Audio;
using Vatsim.Vatis.Voice.Network;
using Vatsim.Vatis.Voice.Utils;
using Vatsim.Vatis.Weather;
using Vatsim.Vatis.Weather.Decoder;
using Vatsim.Vatis.Weather.Decoder.Entity;
using Vatsim.Vatis.Weather.Extensions;
using WatsonWebsocket;
using Notification = Vatsim.Vatis.Ui.Controls.Notification.Notification;
using WindowNotificationManager = Vatsim.Vatis.Ui.Controls.Notification.WindowNotificationManager;

namespace Vatsim.Vatis.Ui.ViewModels;

/// <summary>
/// Represents a ViewModel for managing ATIS station information and operations.
/// </summary>
public class AtisStationViewModel : ReactiveViewModelBase, IDisposable, ISpokenTextSource
{
    private const int TransceiverHeightM = 10;
    private const int TimeConditionIntervalSeconds = 5;
    private static readonly System.Text.RegularExpressions.Regex s_windDirectionRegex =
        new(@"(?<![0-9])[0-9]{3}(?=[0-9]{2,3}|V[0-9]{3}|\b)", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly TimeSpan UnrecordedAtisTimeout = TimeSpan.FromMinutes(5);

    private readonly IAppConfig _appConfig;
    private readonly IProfileRepository _profileRepository;
    private readonly IAtisBuilder _atisBuilder;
    private readonly IWindowFactory _windowFactory;
    private readonly IVatsimDataService _vatsimDataService;
    private readonly INetworkConnection? _networkConnection;
    private readonly IVoiceServerConnection? _voiceServerConnection;
    private readonly IAtisHubConnection _atisHubConnection;
    private readonly IWebsocketService _websocketService;
    private readonly ISessionManager _sessionManager;
    private readonly IDatisRepository _datisRepository;
    private readonly Airport _atisStationAirport;
    private readonly MetarDecoder _metarDecoder = new();
    private readonly CompositeDisposable _disposables = [];
    private readonly SemaphoreSlim _voiceRequestLock = new(1, 1);
    private readonly SemaphoreSlim _buildAtisLock = new(1, 1);
    private readonly string? _identifier;
    private readonly TimeSpan _debounceDelay = TimeSpan.FromSeconds(5);
    private string _activeStaticDefinitionsKey = string.Empty;
    private IReadOnlyList<string> _activeStaticDefinitionTexts = [];
    private DispatcherTimer? _timeConditionTimer;
    private bool _autoFetchDatis;
    private CancellationTokenSource _buildAtisCts = new();
    private CancellationTokenSource _selectedPresetCts = new();
    private CancellationTokenSource _voiceRecordAtisCts = new();
    private CancellationTokenSource _processMetarCts = new();
    private CancellationTokenSource _atisLetterChangedCts = new();
    private CancellationTokenSource _debounceCts = new();
    private AtisPreset? _previousAtisPreset;
    private DecodedMetar? _decodedMetar;
    private DecodedMetar? _networkMetar;
    private DecodedMetar? _overrideMetar;
    private Timer? _publishAtisTimer;
    private Timer? _unrecordedAtisTimer;
    private string? _lastBuiltAtisHubKey;
    private int _notamFreeTextOffset;
    private int _airportConditionsFreeTextOffset;
    private string? _id;
    private string? _tabText;
    private int _ordinal;
    private char _atisLetter;
    private bool _isAtisLetterInputMode;
    private string? _metarString;
    private bool _isMetarOverridden;
    private bool _isMetarInputMode;
    private bool _hasMetarInputError;
    private string? _observationTime;
    private string? _wind;
    private string? _altimeter;
    private bool _isNewAtis;
    private string _atisTypeLabel = "";
    private bool _isCombinedAtis;
    private ObservableCollection<AtisPreset> _atisPresetList = [];
    private AtisPreset? _selectedAtisPreset;
    private TextDocument? _airportConditionsTextDocument = new();
    private TextDocument? _notamsTextDocument = new();
    private bool _useTexToSpeech;
    private RecordedAtisState _recordedAtisState = RecordedAtisState.Disconnected;
    private byte[]? _lastRecordedAtisAudio;
    private RecordedSection? _recordedAirportConditions;
    private RecordedSection? _recordedNotams;
    private NetworkConnectionStatus _networkConnectionStatus = NetworkConnectionStatus.Disconnected;
    private List<ICompletionData> _contractionCompletionData = [];
    private bool _hasUnsavedAirportConditions;
    private bool _hasUnsavedNotams;
    private string? _previousFreeTextNotams;
    private string? _previousFreeTextAirportConditions;
    private bool _isVisibleOnMiniWindow = true;
    private bool _websocketSyncAtisLetter;

    /// <summary>
    /// Initializes a new instance of the <see cref="AtisStationViewModel"/> class.
    /// </summary>
    /// <param name="station">
    /// The ATIS station instance associated with this view model.
    /// </param>
    /// <param name="windowNotificationManager">The notification manager used for displaying notifications.</param>
    /// <param name="connectionFactory">
    /// The network connection factory used to manage network connections.
    /// </param>
    /// <param name="voiceServerConnectionFactory">
    /// The voice server connection factory used to manage voice server connections.
    /// </param>
    /// <param name="appConfig">
    /// The application configuration used for accessing app settings.
    /// </param>
    /// <param name="atisBuilder">
    /// The ATIS builder used to construct ATIS messages.
    /// </param>
    /// <param name="windowFactory">
    /// The window factory used for creating application windows.
    /// </param>
    /// <param name="navDataRepository">
    /// The navigation data repository providing access to navigation data.
    /// </param>
    /// <param name="hubConnection">
    /// The ATIS hub connection for interacting with the central hub.
    /// </param>
    /// <param name="sessionManager">
    /// The session manager handling active user sessions.
    /// </param>
    /// <param name="profileRepository">
    /// The profile repository for accessing user profiles.
    /// </param>
    /// <param name="websocketService">
    /// The websocket service for handling websocket communications.
    /// </param>
    /// <param name="datisRepository">
    /// The D-ATIS repository for fetching real-world D-ATIS data.
    /// </param>
    /// <param name="vatsimDataService">
    /// The VATSIM data feed service, used to include NOTAMs and airport conditions based on online controllers.
    /// </param>
    public AtisStationViewModel(AtisStation station, WindowNotificationManager? windowNotificationManager,
        INetworkConnectionFactory connectionFactory, IVoiceServerConnectionFactory voiceServerConnectionFactory,
        IAppConfig appConfig, IAtisBuilder atisBuilder, IWindowFactory windowFactory,
        INavDataRepository navDataRepository, IAtisHubConnection hubConnection, ISessionManager sessionManager,
        IProfileRepository profileRepository, IWebsocketService websocketService, IDatisRepository datisRepository,
        IVatsimDataService vatsimDataService)
    {
        Id = station.Id;
        Identifier = station.Identifier;
        Ordinal = station.Ordinal;
        AtisStation = station;
        _appConfig = appConfig;
        _atisBuilder = atisBuilder;
        _windowFactory = windowFactory;
        _websocketService = websocketService;
        _atisHubConnection = hubConnection;
        _sessionManager = sessionManager;
        _profileRepository = profileRepository;
        _datisRepository = datisRepository;
        _vatsimDataService = vatsimDataService;
        _autoFetchDatis = _appConfig.AutoFetchDatis;
        _atisStationAirport = navDataRepository.GetAirport(station.Identifier) ??
                              throw new ApplicationException($"{station.Identifier} not found in airport navdata.");

        _atisLetter = AtisStation.CodeRange.Low;

        ReadOnlyAirportConditions = new TextSegmentCollection<TextSegment>(AirportConditionsTextDocument);
        ReadOnlyNotams = new TextSegmentCollection<TextSegment>(NotamsTextDocument);
        NotificationManager = windowNotificationManager;

        switch (station.AtisType)
        {
            case AtisType.Arrival:
                TabText = $"{Identifier}/A";
                AtisTypeLabel = "ARR";
                break;
            case AtisType.Departure:
                TabText = $"{Identifier}/D";
                AtisTypeLabel = "DEP";
                break;
            case AtisType.Combined:
                TabText = Identifier;
                AtisTypeLabel = "";
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        IsCombinedAtis = station.AtisType == AtisType.Combined;
        AtisPresetList = new ObservableCollection<AtisPreset>(station.Presets.OrderBy(x => x.Ordinal));

        OpenStaticAirportConditionsDialogCommand = ReactiveCommand.CreateFromTask(HandleOpenAirportConditionsDialog);
        OpenStaticNotamsDialogCommand = ReactiveCommand.CreateFromTask(HandleOpenStaticNotamsDialog);
        RecordAirportConditionsCommand = ReactiveCommand.CreateFromTask(() => HandleRecordSection(notams: false));
        RecordNotamsCommand = ReactiveCommand.CreateFromTask(() => HandleRecordSection(notams: true));
        ClearRecordedAirportConditionsCommand = ReactiveCommand.CreateFromTask(() => HandleClearRecordedSection(false));
        ClearRecordedNotamsCommand = ReactiveCommand.CreateFromTask(() => HandleClearRecordedSection(true));
        var isConnected = this.WhenAnyValue(x => x.NetworkConnectionStatus)
            .Select(status => status == NetworkConnectionStatus.Connected);
        OverrideMetarCommand = ReactiveCommand.Create(HandleOverrideMetar, isConnected);
        RevertMetarOverrideCommand = ReactiveCommand.CreateFromTask(HandleRevertMetarOverride,
            this.WhenAnyValue(x => x.IsMetarOverridden, x => x.NetworkConnectionStatus,
                (overridden, status) => overridden && status == NetworkConnectionStatus.Connected));

        // An override only applies to the current connection.
        this.WhenAnyValue(x => x.NetworkConnectionStatus)
            .Where(status => status != NetworkConnectionStatus.Connected)
            .Subscribe(_ =>
            {
                _overrideMetar = null;
                IsMetarOverridden = false;
                IsMetarInputMode = false;
            })
            .DisposeWith(_disposables);

        SetAtisLetterCommand = ReactiveCommand.Create<char>(HandleSetAtisLetter);
        ApplyAirportConditionsCommand = ReactiveCommand.Create<bool>(HandleApplyAirportConditions);
        ApplyNotamsCommand = ReactiveCommand.Create<bool>(HandleApplyNotams);
        SelectedPresetChangedCommand = ReactiveCommand.CreateFromTask<AtisPreset>(HandleSelectedAtisPresetChanged);
        AcknowledgeAtisUpdateCommand = ReactiveCommand.Create<PointerPressedEventArgs>(HandleAcknowledgeAtisUpdate);
        DecrementAtisLetterCommand = ReactiveCommand.Create(DecrementAtisLetter);
        AcknowledgeOrIncrementAtisLetterCommand = ReactiveCommand.Create(AcknowledgeOrIncrementAtisLetter);
        NetworkConnectCommand = ReactiveCommand.CreateFromTask(HandleNetworkConnect, this.WhenAnyValue(
            x => x.SelectedAtisPreset,
            x => x.NetworkConnectionStatus,
            (atisPreset, networkStatus) => atisPreset != null && networkStatus != NetworkConnectionStatus.Connecting));
        VoiceRecordAtisCommand = ReactiveCommand.CreateFromTask(HandleVoiceRecordAtisCommand,
            this.WhenAnyValue(
                x => x.Metar,
                x => x.UseTexToSpeech,
                x => x.NetworkConnectionStatus,
                (metar, voiceRecord, networkStatus) => !string.IsNullOrEmpty(metar) && voiceRecord &&
                                                       networkStatus == NetworkConnectionStatus.Connected));

        this.WhenAnyValue(x => x.AirportConditionsTextDocument!.Text)
            .Throttle(TimeSpan.FromSeconds(5))
            .DistinctUntilChanged()
            .WhereNotNull()
            .ObserveOn(RxSchedulers.MainThreadScheduler).Subscribe(_ =>
            {
                // Apply but don't save to profile
                ApplyAirportConditionsCommand.Execute(false).Subscribe();
            }, ex => Log.Error(ex, "Error applying airport conditions"))
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.NotamsTextDocument!.Text)
            .Throttle(TimeSpan.FromSeconds(5))
            .DistinctUntilChanged()
            .WhereNotNull()
            .ObserveOn(RxSchedulers.MainThreadScheduler).Subscribe(_ =>
            {
                // Apply but don't save to profile
                ApplyNotamsCommand.Execute(false).Subscribe();
            }, ex => Log.Error(ex, "Error applying NOTAMs"))
            .DisposeWith(_disposables);

        _websocketService.GetAtisReceived += OnGetAtisReceived;
        _websocketService.AcknowledgeAtisUpdateReceived += OnAcknowledgeAtisUpdateReceived;
        _websocketService.ConfigureAtisReceived += OnConfigureAtisReceived;
        _websocketService.ConnectAtisReceived += OnConnectAtisReceived;
        _websocketService.DisconnectAtisReceived += OnDisconnectAtisReceived;
        _websocketService.SetAtisLetterReceived += OnSetAtisLetterReceived;

        LoadContractionData();

        _networkConnection = connectionFactory.CreateConnection(AtisStation);
        _networkConnection.NetworkConnectionFailed += OnNetworkConnectionFailed;
        _networkConnection.NetworkErrorReceived += OnNetworkErrorReceived;
        _networkConnection.NetworkConnected += OnNetworkConnected;
        _networkConnection.NetworkDisconnected += OnNetworkDisconnected;
        _networkConnection.ChangeServerReceived += OnChangeServerReceived;
        _networkConnection.MetarResponseReceived += OnMetarResponseReceived;
        _networkConnection.KillRequestReceived += OnKillRequestedReceived;
        _voiceServerConnection = voiceServerConnectionFactory.CreateVoiceServerConnection();

        UseTexToSpeech = !AtisStation.AtisVoice.IsAutomatic;
        _disposables.Add(EventBus.Instance.Subscribe<AcknowledgeAllAtisUpdates>(_ =>
        {
            AcknowledgeAtisUpdateCommand.Execute().Subscribe();
        }));
        _disposables.Add(EventBus.Instance.Subscribe<AtisLetterChanged>(HandleLinkedAtisLetterChanged));
        _disposables.Add(EventBus.Instance.Subscribe<LinkedAtisLetterQuery>(HandleLinkedAtisLetterQuery));
        _disposables.Add(EventBus.Instance.Subscribe<AtisVoiceTypeChanged>(evt =>
        {
            if (evt.Id == AtisStation.Id)
            {
                UseTexToSpeech = !evt.UseAutomaticVoice;
            }
        }));
        _activeStaticDefinitionTexts = GetActiveStaticDefinitionTexts();
        _activeStaticDefinitionsKey = string.Join("|", _activeStaticDefinitionTexts);
        MonitorOnlineControllersIfNeeded();
        _disposables.Add(EventBus.Instance.Subscribe<OnlineControllersUpdated>(_ =>
            Dispatcher.UIThread.Post(() => RefreshConditionalDefinitions(rebuildAtis: true))));
        _disposables.Add(EventBus.Instance.Subscribe<StationPresetsChanged>(evt =>
        {
            if (evt.Id == AtisStation.Id)
            {
                AtisPresetList = [.. AtisStation.Presets.OrderBy(x => x.Ordinal)];

                // A preset's runway configuration may have changed.
                RefreshConditionalDefinitions(rebuildAtis: true);
            }
        }));
        _disposables.Add(EventBus.Instance.Subscribe<GeneralSettingsUpdated>(_ =>
        {
            // Start or stop D-ATIS monitoring when the setting is toggled while a D-ATIS preset is already selected.
            if (_appConfig.AutoFetchDatis == _autoFetchDatis)
                return;

            _autoFetchDatis = _appConfig.AutoFetchDatis;

            if (SelectedAtisPreset == null ||
                !string.Equals(SelectedAtisPreset.Name, "D-ATIS", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (_autoFetchDatis)
            {
                _datisRepository.MonitorStation(AtisStation);
            }
            else
            {
                _datisRepository.RemoveStation(AtisStation.Id);
            }
        }));
        _disposables.Add(EventBus.Instance.Subscribe<ContractionsUpdated>(evt =>
        {
            if (evt.StationId == AtisStation.Id)
            {
                LoadContractionData();
            }
        }));
        _disposables.Add(EventBus.Instance.Subscribe<DatisReceived>(evt =>
        {
            if (evt.Result.StationId != AtisStation.Id)
                return;

            if (!_appConfig.AutoFetchDatis)
                return;

            if (SelectedAtisPreset == null ||
                !string.Equals(SelectedAtisPreset.Name, "D-ATIS", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var datisPreset = SelectedAtisPreset;
            Dispatcher.UIThread.Post(() =>
            {
                // Update the preset immediately (in memory only). The text documents are only applied to the
                // preset after a throttle, and connecting rebuilds them from the preset, which would otherwise
                // wipe the D-ATIS text if the user connects right after it was fetched.
                datisPreset.AirportConditions = evt.Result.AirportConditions;
                datisPreset.Notams = evt.Result.Notams;

                if (AirportConditionsTextDocument != null)
                {
                    AirportConditionsTextDocument.Text = evt.Result.AirportConditions;
                }

                if (NotamsTextDocument != null)
                {
                    NotamsTextDocument.Text = evt.Result.Notams;
                }

                // Fetched text isn't a user edit; don't flag it as unsaved.
                HasUnsavedAirportConditions = false;
                HasUnsavedNotams = false;

                if (evt.Result.AtisLetter.HasValue)
                {
                    SetAtisLetterCommand.Execute(evt.Result.AtisLetter.Value).Subscribe();
                }
            });
        }));
        _disposables.Add(EventBus.Instance.Subscribe<AtisHubAtisReceived>(sync =>
        {
            if (sync.Dto.StationId != station.Identifier || sync.Dto.AtisType != station.AtisType)
                return;

            if (NetworkConnectionStatus == NetworkConnectionStatus.Connected)
                return;

            if (!string.IsNullOrEmpty(sync.Dto.Metar))
            {
                _decodedMetar = _metarDecoder.ParseNotStrict(sync.Dto.Metar);
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (NetworkConnectionStatus == NetworkConnectionStatus.Observer)
                {
                    // Only the letter marks a new ATIS. The host can publish the new METAR and the new letter
                    // separately, which flashed the update again after it was acknowledged.
                    if (sync.Dto.AtisLetter != AtisLetter)
                    {
                        IsNewAtis = true;

                        if (!_appConfig.MuteSharedAtisUpdateSound && IsVisibleOnMiniWindow)
                        {
                            NativeAudio.EmitSound(SoundType.Notification);
                        }
                    }
                }

                AtisLetter = sync.Dto.AtisLetter;

                // Only overwrite the weather fields when the hub sync actually carries a METAR. An offline
                // station's sync has an empty METAR, which would otherwise wipe the pre-connection METAR
                // fetched when the station was opened.
                if (!string.IsNullOrEmpty(sync.Dto.Metar))
                {
                    Log.Information("AtisHubAtisReceived: applying hub METAR for {Station}", AtisStation.Identifier);
                    Wind = sync.Dto.Wind;
                    Altimeter = sync.Dto.Altimeter;
                    Metar = sync.Dto.Metar;
                    ObservationTime = _decodedMetar?.Time.Replace(":", "");
                }

                TextAtis = sync.Dto.TextAtis;
                NetworkConnectionStatus = sync.Dto.IsOnline
                    ? NetworkConnectionStatus.Observer
                    : NetworkConnectionStatus.Disconnected;

                // Sync airport conditions and NOTAM text for online ATISes
                if (sync.Dto.IsOnline)
                {
                    if (AirportConditionsTextDocument != null)
                    {
                        AirportConditionsTextDocument.Text = sync.Dto.AirportConditions ?? "";
                    }

                    if (NotamsTextDocument != null)
                    {
                        NotamsTextDocument.Text = sync.Dto.Notams ?? "";
                    }
                }
                else
                {
                    // Clear Airport Conditions and NOTAMs
                    if (AirportConditionsTextDocument != null)
                    {
                        AirportConditionsTextDocument.Text = "";
                    }

                    if (NotamsTextDocument != null)
                    {
                        NotamsTextDocument.Text = "";
                    }
                }
            });
        }));
        _disposables.Add(EventBus.Instance.Subscribe<AtisHubExpiredAtisReceived>(sync =>
        {
            if (sync.Dto.StationId == AtisStation.Identifier &&
                sync.Dto.AtisType == AtisStation.AtisType &&
                NetworkConnectionStatus == NetworkConnectionStatus.Observer)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    // Validate ATIS letter to make sure it's within the configured code range.
                    var isOutOfRange = sync.Dto.AtisLetter < AtisStation.CodeRange.Low ||
                                       sync.Dto.AtisLetter > AtisStation.CodeRange.High;
                    AtisLetter = isOutOfRange ? AtisStation.CodeRange.Low : sync.Dto.AtisLetter;
                    Wind = null;
                    Altimeter = null;
                    Metar = null;
                    ObservationTime = null;
                    NetworkConnectionStatus = NetworkConnectionStatus.Disconnected;
                    IsNewAtis = false;
                    TextAtis = null;

                    // Clear Airport Conditions and NOTAMs
                    if (AirportConditionsTextDocument != null)
                    {
                        AirportConditionsTextDocument.Text = "";
                    }

                    if (NotamsTextDocument != null)
                    {
                        NotamsTextDocument.Text = "";
                    }
                });
            }
        }));
        _disposables.Add(EventBus.Instance.Subscribe<HubConnected>(_ =>
        {
            SubscribeToAtis();

            // After a hub reconnect the hub no longer has our ATIS published under the new connection.
            if (NetworkConnectionStatus == NetworkConnectionStatus.Connected)
            {
                Task.Run(PublishAtisToHub);
            }
        }));
        _disposables.Add(EventBus.Instance.Subscribe<SessionEnded>(_ =>
        {
            if (NetworkConnectionStatus == NetworkConnectionStatus.Connected)
            {
                _atisHubConnection.DisconnectAtis(new AtisHubDto(AtisStation.Identifier, AtisStation.AtisType,
                    AtisLetter));

                _atisBuilder.DisconnectIds(AtisStation, CancellationToken.None).SafeFireAndForget();

                _voiceServerConnection.RemoveBot(_networkConnection.Callsign);
            }

            _voiceServerConnection.Disconnect();
            _networkConnection.Disconnect();
        }));

        this.WhenAnyValue(x => x.IsNewAtis).Subscribe(HandleIsNewAtisChanged);

        MiniWindowTopMostViewModel.Instance.WhenAnyValue(x => x.UseMagneticWind)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(MiniWindowWind)));

        this.WhenAnyValue(x => x.AtisLetter)
            .Select(_ => Observable.FromAsync(() => PublishAtisToWebsocket()))
            .Concat()
            .Subscribe();

        this.WhenAnyValue(x => x.AtisLetter)
            .Skip(1)
            .Subscribe(PublishLinkedAtisLetter);

        this.WhenAnyValue(x => x.AtisLetter)
            .Skip(1)
            .Throttle(TimeSpan.FromSeconds(5))
            .Select(_ => Observable.FromAsync(HandleAtisLetterChanged))
            .Concat()
            .Subscribe(_ => { }, ex => Log.Error(ex, "Error in HandleAtisLetterChanged"));

        this.WhenAnyValue(x => x.NetworkConnectionStatus).Skip(1)
            .Select(status => Observable.FromAsync(() => HandleNetworkStatusChanged(status)))
            .Concat()
            .Subscribe(_ => { }, ex => Log.Error(ex, "Error in HandleNetworkStatusChanged"));

        // Keep the pre-connection display current with the repository's monitored updates.
        _disposables.Add(EventBus.Instance.Subscribe<MetarReceived>(evt =>
        {
            if (!string.Equals(evt.Metar.Icao, AtisStation.Identifier, StringComparison.OrdinalIgnoreCase))
                return;

            Log.Information("MetarReceived: refreshing pre-connection METAR for {Station}", AtisStation.Identifier);
            Dispatcher.UIThread.Post(() =>
            {
                // Once connected, the network METAR path takes over.
                if (NetworkConnectionStatus != NetworkConnectionStatus.Disconnected)
                    return;

                Metar = evt.Metar.RawMetar?.ToUpperInvariant();
                Altimeter = evt.Metar.Pressure?.Value?.ActualUnit == Value.Unit.HectoPascal
                    ? "Q" + evt.Metar.Pressure?.Value?.ActualValue.ToString("0000")
                    : "A" + evt.Metar.Pressure?.Value?.ActualValue.ToString("0000");
                Wind = evt.Metar.SurfaceWind?.RawValue;
                ObservationTime = evt.Metar.Time;
            });
        }));
    }

#pragma warning disable CS8618 // The services are never used by the XAML previewer.
    /// <summary>
    /// Initializes a new instance of the <see cref="AtisStationViewModel"/> class without any services,
    /// for example data in the XAML previewer.
    /// </summary>
    /// <param name="station">The example ATIS station.</param>
    internal AtisStationViewModel(AtisStation station)
    {
        AtisStation = station;
    }
#pragma warning restore CS8618

    /// <summary>
    /// Gets or sets the collection of read-only airport condition text segments.
    /// </summary>
    public TextSegmentCollection<TextSegment> ReadOnlyAirportConditions { get; set; }

    /// <summary>
    /// Gets or sets the collection of read-only NOTAM text segments.
    /// </summary>
    public TextSegmentCollection<TextSegment> ReadOnlyNotams { get; set; }

    /// <summary>
    /// Gets the command to decrement the ATIS letter.
    /// </summary>
    public ReactiveCommand<Unit, Unit> DecrementAtisLetterCommand { get; }

    /// <summary>
    /// Gets the command to acknowledge or increment the ATIS letter.
    /// </summary>
    public ReactiveCommand<Unit, Unit> AcknowledgeOrIncrementAtisLetterCommand { get; }

    /// <summary>
    /// Gets the command to acknowledge an ATIS update.
    /// </summary>
    public ReactiveCommand<PointerPressedEventArgs, Unit> AcknowledgeAtisUpdateCommand { get; }

    /// <summary>
    /// Gets the command for initiating a network connection.
    /// </summary>
    public ReactiveCommand<Unit, Unit> NetworkConnectCommand { get; }

    /// <summary>
    /// Gets the command used to initiate voice recording for ATIS.
    /// </summary>
    public ReactiveCommand<Unit, Unit> VoiceRecordAtisCommand { get; }

    /// <summary>
    /// Gets the command to open the static airport conditions dialog.
    /// </summary>
    public ReactiveCommand<Unit, Unit> OpenStaticAirportConditionsDialogCommand { get; }

    /// <summary>
    /// Gets the command for opening the static NOTAMs dialog.
    /// </summary>
    public ReactiveCommand<Unit, Unit> OpenStaticNotamsDialogCommand { get; }

    /// <summary>
    /// Gets the command to record the airport conditions.
    /// </summary>
    public ReactiveCommand<Unit, Unit> RecordAirportConditionsCommand { get; }

    /// <summary>
    /// Gets the command to record the NOTAMs.
    /// </summary>
    public ReactiveCommand<Unit, Unit> RecordNotamsCommand { get; }

    /// <summary>
    /// Gets the command to discard the airport conditions recording.
    /// </summary>
    public ReactiveCommand<Unit, Unit> ClearRecordedAirportConditionsCommand { get; }

    /// <summary>
    /// Gets the command to discard the NOTAMs recording.
    /// </summary>
    public ReactiveCommand<Unit, Unit> ClearRecordedNotamsCommand { get; }

    /// <summary>
    /// Gets a value indicating whether the airport conditions or NOTAMs can be recorded by hand.
    /// They are spliced into the synthesized or stitched voice ATIS, so the station must build its own audio.
    /// </summary>
    public bool CanRecordSections => AtisStation.AtisVoice.IsAutomatic;

    /// <summary>
    /// Gets a value indicating whether a recording is replacing the spoken airport conditions.
    /// </summary>
    public bool HasRecordedAirportConditions => _recordedAirportConditions != null;

    /// <summary>
    /// Gets a value indicating whether a recording is replacing the spoken NOTAMs.
    /// </summary>
    public bool HasRecordedNotams => _recordedNotams != null;

    /// <summary>
    /// Gets the command that prompts for a METAR to use in place of the one received from the network.
    /// </summary>
    public ReactiveCommand<Unit, Unit> OverrideMetarCommand { get; }

    /// <summary>
    /// Gets the command that discards the METAR override and reverts to the METAR received from the network.
    /// </summary>
    public ReactiveCommand<Unit, Unit> RevertMetarOverrideCommand { get; }

    /// <summary>
    /// Gets the command executed when the selected ATIS preset changes.
    /// </summary>
    public ReactiveCommand<AtisPreset, Unit> SelectedPresetChangedCommand { get; }

    /// <summary>
    /// Gets the command that updates the ATIS with the changed airport conditions.
    /// </summary>
    /// <remarks>
    /// Pass <c>true</c> to save the changes to the profile; <c>false</c> to apply them temporarily.
    /// </remarks>
    public ReactiveCommand<bool, Unit> ApplyAirportConditionsCommand { get; }

    /// <summary>
    /// Gets the command that updates the ATIS with the changed NOTAMs.
    /// </summary>
    /// <remarks>
    /// Pass <c>true</c> to save the changes to the profile; <c>false</c> to apply them temporarily.
    /// </remarks>
    public ReactiveCommand<bool, Unit> ApplyNotamsCommand { get; }

    /// <summary>
    /// Gets the ATIS station.
    /// </summary>
    public AtisStation AtisStation { get; }

    /// <summary>
    /// Gets the unique identifier for the ATIS station.
    /// </summary>
    public string? Id
    {
        get => _id;
        private set => this.RaiseAndSetIfChanged(ref _id, value);
    }

    /// <summary>
    /// Gets the identifier associated with the ATIS station.
    /// </summary>
    public string? Identifier
    {
        get => _identifier;
        private init => this.RaiseAndSetIfChanged(ref _identifier, value);
    }

    /// <summary>
    /// Gets or sets the text displayed on the tab for the ATIS station.
    /// </summary>
    public string? TabText
    {
        get => _tabText;
        set => this.RaiseAndSetIfChanged(ref _tabText, value);
    }

    /// <summary>
    /// Gets or sets the ATIS letter associated with the station.
    /// </summary>
    public char AtisLetter
    {
        get => _atisLetter;
        set => this.RaiseAndSetIfChanged(ref _atisLetter, value);
    }

    /// <summary>
    /// Gets or sets the current text ATIS. Writes through to the station and raises change notification
    /// so bindings (e.g. the mini-window tooltip) stay current.
    /// </summary>
    public string? TextAtis
    {
        get
        {
            return AtisStation.TextAtis;
        }

        set
        {
            if (AtisStation.TextAtis == value)
                return;

            AtisStation.TextAtis = value;
            this.RaisePropertyChanged();
        }
    }

    /// <summary>
    /// Gets the range of valid ATIS code letters associated with the ATIS station.
    /// </summary>
    public CodeRangeMeta CodeRange => AtisStation.CodeRange;

    /// <summary>
    /// Gets or sets a value indicating whether the ATIS letter input mode is active.
    /// </summary>
    public bool IsAtisLetterInputMode
    {
        get => _isAtisLetterInputMode;
        set => this.RaiseAndSetIfChanged(ref _isAtisLetterInputMode, value);
    }

    /// <summary>
    /// Gets or sets the observation time of the METAR.
    /// </summary>
    public string? ObservationTime
    {
        get => _observationTime;
        set => this.RaiseAndSetIfChanged(ref _observationTime, value);
    }

    /// <summary>
    /// Gets or sets the METAR string for the ATIS station.
    /// </summary>
    public string? Metar
    {
        get => _metarString;
        set => this.RaiseAndSetIfChanged(ref _metarString, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the METAR is currently being edited.
    /// </summary>
    public bool IsMetarInputMode
    {
        get => _isMetarInputMode;
        set => this.RaiseAndSetIfChanged(ref _isMetarInputMode, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the METAR being edited failed validation.
    /// </summary>
    public bool HasMetarInputError
    {
        get => _hasMetarInputError;
        set => this.RaiseAndSetIfChanged(ref _hasMetarInputError, value);
    }

    /// <summary>
    /// Gets a value indicating whether the METAR in use has been manually overridden.
    /// </summary>
    public bool IsMetarOverridden
    {
        get => _isMetarOverridden;
        private set => this.RaiseAndSetIfChanged(ref _isMetarOverridden, value);
    }

    /// <summary>
    /// Gets or sets the wind information associated with the ATIS station.
    /// </summary>
    public string? Wind
    {
        get
        {
            return _wind;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _wind, value?.Trim());
            this.RaisePropertyChanged(nameof(MiniWindowWind));
        }
    }

    /// <summary>
    /// Gets the wind shown in the mini-window. When the mini-window magnetic wind option is enabled and
    /// magnetic variation is configured for this station, the wind directions have it applied.
    /// </summary>
    public string? MiniWindowWind
    {
        get
        {
            var magVar = AtisStation.AtisFormat.SurfaceWind.MagneticVariation;
            if (string.IsNullOrEmpty(_wind) ||
                !MiniWindowTopMostViewModel.Instance.UseMagneticWind ||
                !magVar.Enabled)
            {
                return _wind;
            }

            return s_windDirectionRegex.Replace(_wind, m =>
                int.Parse(m.Value).ApplyMagVar(true, magVar.MagneticDegrees).ToString("000"));
        }
    }

    /// <summary>
    /// Gets or sets the altimeter value as a string representation.
    /// </summary>
    public string? Altimeter
    {
        get => _altimeter;
        set => this.RaiseAndSetIfChanged(ref _altimeter, value?.Trim());
    }

    /// <summary>
    /// Gets or sets a value indicating whether the ATIS is new.
    /// </summary>
    public bool IsNewAtis
    {
        get => _isNewAtis;
        set => this.RaiseAndSetIfChanged(ref _isNewAtis, value);
    }

    /// <summary>
    /// Gets or sets the ATIS type label.
    /// </summary>
    public string AtisTypeLabel
    {
        get => _atisTypeLabel;
        set => this.RaiseAndSetIfChanged(ref _atisTypeLabel, value);
    }

    /// <summary>
    /// Gets a value indicating whether the ATIS station type is "Combined".
    /// </summary>
    public bool IsCombinedAtis
    {
        get => _isCombinedAtis;
        private set => this.RaiseAndSetIfChanged(ref _isCombinedAtis, value);
    }

    /// <summary>
    /// Gets or sets the collection of ATIS presets.
    /// </summary>
    public ObservableCollection<AtisPreset> AtisPresetList
    {
        get => _atisPresetList;
        set => this.RaiseAndSetIfChanged(ref _atisPresetList, value);
    }

    /// <summary>
    /// Gets the currently selected ATIS preset.
    /// </summary>
    public AtisPreset? SelectedAtisPreset
    {
        get => _selectedAtisPreset;
        private set => this.RaiseAndSetIfChanged(ref _selectedAtisPreset, value);
    }

    /// <summary>
    /// Gets the free text representation of the airport conditions.
    /// </summary>
    public string? AirportConditionsFreeText => AirportConditionsTextDocument?.Text;

    /// <summary>
    /// Gets or sets the text document containing airport conditions.
    /// </summary>
    public TextDocument? AirportConditionsTextDocument
    {
        get => _airportConditionsTextDocument;
        set => this.RaiseAndSetIfChanged(ref _airportConditionsTextDocument, value);
    }

    /// <summary>
    /// Gets the free-text representation of the NOTAMs from the text document.
    /// </summary>
    public string? NotamsFreeText => _notamsTextDocument?.Text;

    /// <summary>
    /// Gets or sets the NOTAMs text document for editing operations.
    /// </summary>
    public TextDocument? NotamsTextDocument
    {
        get => _notamsTextDocument;
        set => this.RaiseAndSetIfChanged(ref _notamsTextDocument, value);
    }

    /// <summary>
    /// Gets or sets the network connection status of the ATIS station.
    /// </summary>
    public NetworkConnectionStatus NetworkConnectionStatus
    {
        get => _networkConnectionStatus;
        set => this.RaiseAndSetIfChanged(ref _networkConnectionStatus, value);
    }

    /// <summary>
    /// Gets or sets the status of a manually recorded ATIS.
    /// </summary>
    public RecordedAtisState RecordedAtisState
    {
        get => _recordedAtisState;
        set => this.RaiseAndSetIfChanged(ref _recordedAtisState, value);
    }

    /// <summary>
    /// Gets or sets the collection of contraction completion data used for auto-completion.
    /// </summary>
    public List<ICompletionData> ContractionCompletionData
    {
        get => _contractionCompletionData;
        set => this.RaiseAndSetIfChanged(ref _contractionCompletionData, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether there are unsaved changes to the airport conditions.
    /// </summary>
    public bool HasUnsavedAirportConditions
    {
        get => _hasUnsavedAirportConditions;
        set => this.RaiseAndSetIfChanged(ref _hasUnsavedAirportConditions, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether there are unsaved changes to the NOTAMs.
    /// </summary>
    public bool HasUnsavedNotams
    {
        get => _hasUnsavedNotams;
        set => this.RaiseAndSetIfChanged(ref _hasUnsavedNotams, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the station is visible on the mini-window.
    /// </summary>
    public bool IsVisibleOnMiniWindow
    {
        get => _isVisibleOnMiniWindow;
        set => this.RaiseAndSetIfChanged(ref _isVisibleOnMiniWindow, value);
    }

    /// <summary>
    /// Gets a value indicating the ATIS type.
    /// </summary>
    public AtisType AtisType => AtisStation.AtisType;

    /// <summary>
    /// Gets or sets a value indicating the station sort ordinal.
    /// </summary>
    public int Ordinal
    {
        get => _ordinal;
        set => this.RaiseAndSetIfChanged(ref _ordinal, value);
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> BuiltInContractions => _atisBuilder.BuiltInContractions;

    private ReactiveCommand<char, Unit> SetAtisLetterCommand { get; }

    private WindowNotificationManager? NotificationManager { get; }

    private bool UseTexToSpeech
    {
        get => _useTexToSpeech;
        set => this.RaiseAndSetIfChanged(ref _useTexToSpeech, value);
    }

    /// <summary>
    /// Disconnects the current network connection and updates the network connection status
    /// to <see cref="NetworkConnectionStatus.Disconnected"/>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public async Task Disconnect()
    {
        if (_networkConnection != null)
        {
            // Disconnect voice ATIS
            _voiceServerConnection?.RemoveBot(_networkConnection.Callsign);
            _voiceServerConnection?.Disconnect();

            // Disconnect from network
            _networkConnection?.Disconnect();
        }

        // Flag ATIS as disconnected on the hub
        try
        {
            await _atisHubConnection.DisconnectAtis(new AtisHubDto(AtisStation.Identifier, AtisStation.AtisType,
                AtisLetter));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to disconnect ATIS from hub.");
        }

        // Clear the ATIS on the configured IDS endpoint
        try
        {
            await _atisBuilder.DisconnectIds(AtisStation, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to disconnect ATIS from IDS.");
        }

        // Set network connection status as disconnected
        NetworkConnectionStatus = NetworkConnectionStatus.Disconnected;
        RecordedAtisState = RecordedAtisState.Disconnected;
        _lastRecordedAtisAudio = null;

        // Section recordings only last for the session.
        SetRecordedSection(notams: false, null);
        SetRecordedSection(notams: true, null);
    }

    /// <summary>
    /// Gets the enabled airport conditions or NOTAMs that have a condition, which the user can turn on by hand.
    /// </summary>
    /// <param name="notams">True for the NOTAMs, false for the airport conditions.</param>
    /// <returns>The conditional definitions in order.</returns>
    public IReadOnlyList<StaticDefinition> GetConditionalDefinitions(bool notams)
    {
        return (notams ? AtisStation.NotamDefinitions : AtisStation.AirportConditionDefinitions)
            .Where(x => x.Enabled && !x.IsSpacer && StaticDefinitionFilter.HasCondition(x))
            .OrderBy(x => x.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Gets the enabled airport conditions or NOTAMs that have no condition, which the user can turn off by hand.
    /// </summary>
    /// <param name="notams">True for the NOTAMs, false for the airport conditions.</param>
    /// <returns>The unconditional definitions in order.</returns>
    public IReadOnlyList<StaticDefinition> GetUnconditionalDefinitions(bool notams)
    {
        return (notams ? AtisStation.NotamDefinitions : AtisStation.AirportConditionDefinitions)
            .Where(x => x.Enabled && !x.IsSpacer && !StaticDefinitionFilter.HasCondition(x))
            .OrderBy(x => x.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Leaves a definition out of the ATIS, or puts it back. This only lasts until the app restarts.
    /// </summary>
    /// <param name="definition">The definition to change.</param>
    /// <param name="hidden">True to leave the definition out whatever its conditions.</param>
    public void SetDefinitionHidden(StaticDefinition definition, bool hidden)
    {
        if (hidden ? !AtisStation.HiddenDefinitions.Add(definition) : !AtisStation.HiddenDefinitions.Remove(definition))
            return;

        RefreshConditionalDefinitions(rebuildAtis: true, force: true);
    }

    /// <summary>
    /// Turns a conditional definition on regardless of its conditions, or back to following them. This only lasts
    /// until the app restarts.
    /// </summary>
    /// <param name="definition">The definition to change.</param>
    /// <param name="forced">True to include the definition even when its conditions are not met.</param>
    public void SetDefinitionForced(StaticDefinition definition, bool forced)
    {
        if (forced ? !AtisStation.ForcedDefinitions.Add(definition) : !AtisStation.ForcedDefinitions.Remove(definition))
            return;

        RefreshConditionalDefinitions(rebuildAtis: true);
    }

    /// <summary>
    /// Gets the airport conditions or NOTAMs that are currently included, in the order they appear in the ATIS.
    /// </summary>
    /// <param name="notams">True for the NOTAMs, false for the airport conditions.</param>
    /// <returns>The included definitions that have text.</returns>
    public IReadOnlyList<StaticDefinition> GetIncludedDefinitions(bool notams)
    {
        return StaticDefinitionFilter.GetActive(
                notams ? AtisStation.NotamDefinitions : AtisStation.AirportConditionDefinitions,
                _vatsimDataService.OnlineControllers, _decodedMetar, AtisStation.AtisFormat,
                forced: AtisStation.ForcedDefinitions, ordinalOverrides: AtisStation.OrdinalOverrides,
                hidden: AtisStation.HiddenDefinitions, runways: ActiveRunways.From(SelectedAtisPreset))
            .Where(x => !x.IsSpacer)
            .ToList();
    }

    /// <summary>
    /// Moves an included definition one place up or down by swapping positions with its neighbor. This only lasts
    /// until the app restarts.
    /// </summary>
    /// <param name="definition">The definition to move.</param>
    /// <param name="notams">True if the definition is a NOTAM, false if it is an airport condition.</param>
    /// <param name="up">True to move it earlier in the ATIS, false to move it later.</param>
    public void MoveDefinition(StaticDefinition definition, bool notams, bool up)
    {
        var included = GetIncludedDefinitions(notams);
        var index = included.ToList().IndexOf(definition);
        var neighbor = index + (up ? -1 : 1);
        if (index < 0 || neighbor < 0 || neighbor >= included.Count)
            return;

        var overrides = AtisStation.OrdinalOverrides;
        var other = included[neighbor];
        var position = overrides.GetValueOrDefault(definition, definition.Ordinal);
        overrides[definition] = overrides.GetValueOrDefault(other, other.Ordinal);
        overrides[other] = position;

        RefreshConditionalDefinitions(rebuildAtis: true, force: true);
    }

    /// <summary>
    /// Validates the given METAR and uses it in place of the one received from the network.
    /// </summary>
    /// <param name="text">The raw METAR text.</param>
    /// <param name="error">The reason the METAR was rejected, if it was.</param>
    /// <returns>True if the override was applied.</returns>
    public bool TryOverrideMetar(string? text, out string? error)
    {
        error = null;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            error = "Enter a METAR.";
            return false;
        }

        // Nothing changed, so there is no new ATIS to publish.
        if (string.Equals(text, Metar?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            HasMetarInputError = false;
            IsMetarInputMode = false;
            return true;
        }

        DecodedMetar overrideMetar;
        try
        {
            overrideMetar = _metarDecoder.ParseNotStrict(text);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }

        if (!overrideMetar.IsValid)
        {
            error = overrideMetar.DecodingExceptions[0].Message;
            return false;
        }

        _overrideMetar = overrideMetar;
        IsMetarOverridden = true;
        HasMetarInputError = false;
        IsMetarInputMode = false;
        ProcessMetarResponseAsync(new MetarResponseReceived(overrideMetar, true), userInitiated: true).SafeFireAndForget();
        return true;
    }

    /// <summary>
    /// Subscribes to ATIS on hub server.
    /// </summary>
    public void SubscribeToAtis()
    {
        _atisHubConnection.SubscribeToAtis(new SubscribeDto(AtisStation.Identifier, AtisStation.AtisType))
            .SafeFireAndForget(onException: ex => Log.Error(ex, "Failed to subscribe to ATIS on hub server"));
    }

    /// <summary>
    /// Applies a pre-fetched METAR to the pre-connection display. The batch fetch in
    /// <see cref="MainWindowViewModel.PopulateAtisStations"/> supplies these when the profile is loaded.
    /// </summary>
    /// <param name="metar">
    /// The decoded METAR to display.
    /// </param>
    public void ApplyInitialMetar(DecodedMetar metar)
    {
        Log.Information("ApplyInitialMetar: {Station} -> {Metar}", AtisStation.Identifier, metar.RawMetar);

        Dispatcher.UIThread.Post(() =>
        {
            // Don't clobber a METAR that arrived over the network or hub while fetching.
            if (NetworkConnectionStatus != NetworkConnectionStatus.Disconnected)
                return;

            Metar = metar.RawMetar?.ToUpperInvariant();
            Altimeter = metar.Pressure?.Value?.ActualUnit == Value.Unit.HectoPascal
                ? "Q" + metar.Pressure?.Value?.ActualValue.ToString("0000")
                : "A" + metar.Pressure?.Value?.ActualValue.ToString("0000");
            Wind = metar.SurfaceWind?.RawValue;
            ObservationTime = metar.Time;
        });
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _datisRepository.RemoveStation(AtisStation.Id);
        _disposables.Dispose();
        _timeConditionTimer?.Stop();

        _websocketService.GetAtisReceived -= OnGetAtisReceived;
        _websocketService.AcknowledgeAtisUpdateReceived -= OnAcknowledgeAtisUpdateReceived;
        _websocketService.ConfigureAtisReceived -= OnConfigureAtisReceived;
        _websocketService.ConnectAtisReceived -= OnConnectAtisReceived;
        _websocketService.DisconnectAtisReceived -= OnDisconnectAtisReceived;
        _websocketService.SetAtisLetterReceived -= OnSetAtisLetterReceived;

        if (_networkConnection != null)
        {
            _networkConnection.NetworkConnectionFailed -= OnNetworkConnectionFailed;
            _networkConnection.NetworkErrorReceived -= OnNetworkErrorReceived;
            _networkConnection.NetworkConnected -= OnNetworkConnected;
            _networkConnection.NetworkDisconnected -= OnNetworkDisconnected;
            _networkConnection.ChangeServerReceived -= OnChangeServerReceived;
            _networkConnection.MetarResponseReceived -= OnMetarResponseReceived;
            _networkConnection.KillRequestReceived -= OnKillRequestedReceived;
        }

        _publishAtisTimer?.Dispose();
        _publishAtisTimer = null;
        StopUnrecordedAtisTimer();

        DecrementAtisLetterCommand.Dispose();
        AcknowledgeOrIncrementAtisLetterCommand.Dispose();
        AcknowledgeAtisUpdateCommand.Dispose();
        NetworkConnectCommand.Dispose();
        VoiceRecordAtisCommand.Dispose();
        OpenStaticAirportConditionsDialogCommand.Dispose();
        OpenStaticNotamsDialogCommand.Dispose();
        OverrideMetarCommand.Dispose();
        RevertMetarOverrideCommand.Dispose();
        SelectedPresetChangedCommand.Dispose();
        ApplyAirportConditionsCommand.Dispose();
        ApplyNotamsCommand.Dispose();

        // Dispose cancellation tokens
        _processMetarCts.Dispose();
        _voiceRecordAtisCts.Dispose();
        _selectedPresetCts.Dispose();
        _atisLetterChangedCts.Dispose();
        _buildAtisCts.Dispose();
        _debounceCts.Dispose();

        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public string? GetSpokenText(string token)
    {
        try
        {
            return _atisBuilder.GetSpokenText(token, AtisStation);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private AtisLetterLinkMeta? GetActiveLetterLink()
    {
        return AtisStation.LetterLink is { Enabled: true } link ? link : null;
    }

    private void PublishLinkedAtisLetter(char letter)
    {
        if (AtisStation.AtisType == AtisType.Combined)
            return;

        EventBus.Instance.Publish(new AtisLetterChanged(
            AtisStation.Id, AtisStation.Identifier, AtisStation.AtisType, letter, GetActiveLetterLink()));
    }

    private void HandleLinkedAtisLetterChanged(AtisLetterChanged evt)
    {
        // Either station of the pair can turn linking on, and the one that did decides the offset.
        var link = GetActiveLetterLink() ?? evt.Link;
        if (link == null || evt.StationId == AtisStation.Id ||
            evt.Identifier != AtisStation.Identifier || evt.AtisType == AtisStation.AtisType ||
            AtisStation.AtisType == AtisType.Combined || NetworkConnectionStatus == NetworkConnectionStatus.Observer)
            return;

        if (GetLinkedLetter(evt.Letter, link) is { } linked)
            Dispatcher.UIThread.Post(() => AtisLetter = linked);
    }

    private void HandleLinkedAtisLetterQuery(LinkedAtisLetterQuery query)
    {
        if (query.StationId == AtisStation.Id || query.Identifier != AtisStation.Identifier ||
            query.AtisType == AtisStation.AtisType || AtisStation.AtisType == AtisType.Combined ||
            NetworkConnectionStatus != NetworkConnectionStatus.Connected)
            return;

        query.PartnerLetter = AtisLetter;
        query.PartnerLink = GetActiveLetterLink();
    }

    // The arrival letter is offset letters ahead of the departure letter, wrapping within the code range. The
    // offset defaults to half the range so the two letters are as far apart as possible (13 for A-Z).
    private char? GetLinkedLetter(char partnerLetter, AtisLetterLinkMeta link)
    {
        var low = AtisStation.CodeRange.Low;
        var size = AtisStation.CodeRange.High - low + 1;
        var index = partnerLetter - low;
        if (index < 0 || index >= size)
            return null;

        var offset = link.Offset ?? size / 2;
        if (AtisStation.AtisType == AtisType.Departure)
            offset = -offset;

        return (char)(low + ((((index + offset) % size) + size) % size));
    }

    // Lines this station up with its partner before connecting. A partner that is already online keeps its
    // letter and this station moves to match; otherwise the idle partner is moved to match this one. Only
    // stations in this app are considered, so linking never reacts to another controller's ATIS.
    private void AlignLinkedAtisLetter()
    {
        if (AtisStation.AtisType == AtisType.Combined)
            return;

        var query = new LinkedAtisLetterQuery(AtisStation.Id, AtisStation.Identifier, AtisStation.AtisType);
        EventBus.Instance.Publish(query);

        var link = GetActiveLetterLink() ?? query.PartnerLink;
        if (link == null)
            return;

        if (query.PartnerLetter is { } partnerLetter)
        {
            if (GetLinkedLetter(partnerLetter, link) is { } linked)
                AtisLetter = linked;
        }
        else
        {
            PublishLinkedAtisLetter(AtisLetter);
        }
    }

    private void HandleSetAtisLetter(char letter)
    {
        if (letter < AtisStation.CodeRange.Low || letter > AtisStation.CodeRange.High)
            return;
        AtisLetter = letter;
    }

    private void HandleApplyAirportConditions(bool saveToProfile)
    {
        ApplyAirportConditions(saveToProfile);
    }

    private void HandleApplyNotams(bool saveToProfile)
    {
        ApplyNotams(saveToProfile);
    }

    private void ApplyNotams(bool saveToProfile)
    {
        if (SelectedAtisPreset == null)
            return;

        string? freeText;

        var readonlySegment = ReadOnlyNotams.FirstSegment;
        if (readonlySegment != null)
        {
            freeText = readonlySegment.StartOffset > 0
                ? NotamsTextDocument?.Text[..readonlySegment.StartOffset]
                : NotamsTextDocument?.Text[readonlySegment.Length..];
        }
        else
        {
            freeText = NotamsTextDocument?.Text;
        }

        SelectedAtisPreset.Notams = freeText?.Trim();

        if (saveToProfile && _sessionManager.CurrentProfile != null)
        {
            _profileRepository.Save(_sessionManager.CurrentProfile);
            HasUnsavedNotams = false;
        }

        // Cancel previous request
        _buildAtisCts.Cancel();
        _buildAtisCts = new CancellationTokenSource();
        var localToken = _buildAtisCts.Token;

        BuildAtis(localToken, notifySubscribers: false).SafeFireAndForget(onException: exception =>
        {
            NotificationManager?.Show(
                new Notification("Error Building ATIS", "See log for details: " + exception.Message),
                NotificationType.Error,
                expiration: TimeSpan.Zero
            );
            Log.Error(exception, "BuildAtis Exception");
        });
    }

    private void ApplyAirportConditions(bool saveToProfile)
    {
        if (SelectedAtisPreset == null)
            return;

        string? freeText;

        var readonlySegment = ReadOnlyAirportConditions.FirstSegment;
        if (readonlySegment != null)
        {
            freeText = readonlySegment.StartOffset > 0
                ? AirportConditionsTextDocument?.Text[..readonlySegment.StartOffset]
                : AirportConditionsTextDocument?.Text[readonlySegment.Length..];
        }
        else
        {
            freeText = AirportConditionsTextDocument?.Text;
        }

        SelectedAtisPreset.AirportConditions = freeText?.Trim();

        if (saveToProfile && _sessionManager.CurrentProfile != null)
        {
            _profileRepository.Save(_sessionManager.CurrentProfile);
            HasUnsavedAirportConditions = false;
        }

        // Cancel previous request
        _buildAtisCts.Cancel();
        _buildAtisCts = new CancellationTokenSource();
        var localToken = _buildAtisCts.Token;

        BuildAtis(localToken, notifySubscribers: false).SafeFireAndForget(onException: exception =>
        {
            NotificationManager?.Show(
                new Notification("Error Building ATIS", "See log for details: " + exception.Message),
                NotificationType.Error,
                expiration: TimeSpan.Zero
            );
            Log.Error(exception, "BuildAtis Exception");
        });
    }

    private void LoadContractionData()
    {
        ContractionCompletionData.Clear();

        foreach (var contraction in AtisStation.Contractions.ToList())
        {
            if (contraction is { VariableName: not null, Voice: not null })
                ContractionCompletionData.Add(new AutoCompletionData(contraction.VariableName, contraction.Voice));
        }

        this.RaisePropertyChanged(nameof(ContractionCompletionData));
    }

    private async Task HandleOpenStaticNotamsDialog()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime)
            return;

        if (lifetime.MainWindow == null)
            return;

        var dlg = _windowFactory.CreateStaticNotamsDialog();
        dlg.Topmost = lifetime.MainWindow.Topmost;
        if (dlg.DataContext is StaticNotamsDialogViewModel viewModel)
        {
            viewModel.Definitions = new ObservableCollection<StaticDefinition>(AtisStation.NotamDefinitions);
            viewModel.ContractionCompletionData = ContractionCompletionData;
            viewModel.Runways = ActiveRunways.FromPresets(AtisStation.Presets);
            viewModel.SpokenTextSource = this;
            viewModel.IncludeBeforeFreeText = AtisStation.NotamsBeforeFreeText;
            viewModel.Separator = AtisStation.NotamsSeparator;

            viewModel.WhenAnyValue(x => x.Separator).Skip(1).Subscribe(val =>
            {
                AtisStation.NotamsSeparator = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.WhenAnyValue(x => x.IncludeBeforeFreeText).Subscribe(val =>
            {
                AtisStation.NotamsBeforeFreeText = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.Definitions.ToObservableChangeSet().AutoRefresh(x => x.Enabled).Bind(out var changes).Subscribe(
                _ =>
                {
                    AtisStation.NotamDefinitions.Clear();
                    AtisStation.NotamDefinitions.AddRange(changes);
                    if (_sessionManager.CurrentProfile != null)
                        _profileRepository.Save(_sessionManager.CurrentProfile);
                });

            viewModel.Definitions.CollectionChanged += (_, _) =>
            {
                var idx = 0;
                AtisStation.OrdinalOverrides.Clear();
                AtisStation.NotamDefinitions.Clear();
                foreach (var item in viewModel.Definitions)
                {
                    item.Ordinal = ++idx;
                    AtisStation.NotamDefinitions.Add(item);
                }

                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            };
        }

        await dlg.ShowDialog(lifetime.MainWindow);

        MonitorOnlineControllersIfNeeded();

        if (NetworkConnectionStatus != NetworkConnectionStatus.Observer)
        {
            // Update the free-form text area after the dialog is closed
            PopulateNotams();
        }
    }

    private async Task HandleOpenAirportConditionsDialog()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime)
            return;

        if (lifetime.MainWindow == null)
            return;

        var dlg = _windowFactory.CreateStaticAirportConditionsDialog();
        dlg.Topmost = lifetime.MainWindow.Topmost;
        if (dlg.DataContext is StaticAirportConditionsDialogViewModel viewModel)
        {
            viewModel.Definitions = new ObservableCollection<StaticDefinition>(AtisStation.AirportConditionDefinitions);
            viewModel.ContractionCompletionData = ContractionCompletionData;
            viewModel.Runways = ActiveRunways.FromPresets(AtisStation.Presets);
            viewModel.SpokenTextSource = this;
            viewModel.IncludeBeforeFreeText = AtisStation.AirportConditionsBeforeFreeText;
            viewModel.Separator = AtisStation.AirportConditionsSeparator;

            viewModel.WhenAnyValue(x => x.Separator).Skip(1).Subscribe(val =>
            {
                AtisStation.AirportConditionsSeparator = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.WhenAnyValue(x => x.IncludeBeforeFreeText).Subscribe(val =>
            {
                AtisStation.AirportConditionsBeforeFreeText = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.Definitions.ToObservableChangeSet().AutoRefresh(x => x.Enabled).Bind(out var changes).Subscribe(
                _ =>
                {
                    AtisStation.AirportConditionDefinitions.Clear();
                    AtisStation.AirportConditionDefinitions.AddRange(changes);
                    if (_sessionManager.CurrentProfile != null)
                        _profileRepository.Save(_sessionManager.CurrentProfile);
                });

            viewModel.Definitions.CollectionChanged += (_, _) =>
            {
                var idx = 0;
                AtisStation.OrdinalOverrides.Clear();
                AtisStation.AirportConditionDefinitions.Clear();
                foreach (var item in viewModel.Definitions)
                {
                    item.Ordinal = ++idx;
                    AtisStation.AirportConditionDefinitions.Add(item);
                }

                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            };
        }

        await dlg.ShowDialog(lifetime.MainWindow);

        MonitorOnlineControllersIfNeeded();

        if (NetworkConnectionStatus != NetworkConnectionStatus.Observer)
        {
            // Update the free-form text area after the dialog is closed
            PopulateAirportConditions();
        }
    }

    private void OnKillRequestedReceived(object? sender, KillRequestReceived e)
    {
        NativeAudio.EmitSound(SoundType.Error);

        var message = string.IsNullOrEmpty(e.Reason)
            ? $"{_networkConnection?.Callsign} forcefully disconnected from the network."
            : $"{_networkConnection?.Callsign} forcefully disconnected from network.\nReason: {e.Reason}";
        NotificationManager?.Show(
            new Notification("Disconnected", message),
            type: NotificationType.Error,
            expiration: TimeSpan.Zero
        );
        PublishConnectionError(ConnectionErrorReason.Killed, message);

        Dispatcher.UIThread.Post(() =>
        {
            Wind = null;
            Altimeter = null;
            Metar = null;
            ObservationTime = null;
        });
    }

    private void RestoreMainWindowForDialog(IClassicDesktopStyleApplicationLifetime lifetime)
    {
        // The dialog needs a visible owner, so leave the mini window and restore the main window first.
        if (lifetime.MainWindow == null || lifetime.MainWindow.IsVisible)
            return;

        foreach (var miniWindow in lifetime.Windows.OfType<Ui.Windows.MiniWindow>().ToList())
        {
            miniWindow.Close();
        }

        lifetime.MainWindow.Show();
    }

    private void SetRecordedSection(bool notams, RecordedSection? section)
    {
        if (notams)
        {
            _recordedNotams = section;
            this.RaisePropertyChanged(nameof(HasRecordedNotams));
        }
        else
        {
            _recordedAirportConditions = section;
            this.RaisePropertyChanged(nameof(HasRecordedAirportConditions));
        }
    }

    private async Task HandleClearRecordedSection(bool notams)
    {
        SetRecordedSection(notams, null);
        await RequestVoiceAtis(CancellationToken.None);
    }

    private async Task HandleRecordSection(bool notams)
    {
        try
        {
            if (SelectedAtisPreset == null || _decodedMetar == null)
                return;

            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime ||
                lifetime.MainWindow == null)
            {
                return;
            }

            // Typed text only reaches the preset after a short delay, so apply it now.
            if (notams)
                ApplyNotams(saveToProfile: false);
            else
                ApplyAirportConditions(saveToProfile: false);

            var name = notams ? "NOTAMs" : "airport conditions";
            var sections = await _atisBuilder.BuildVoiceSectionText(AtisStation, SelectedAtisPreset, AtisLetter,
                _decodedMetar, CancellationToken.None);
            var spoken = notams ? sections.Notams : sections.AirportConditions;
            if (string.IsNullOrWhiteSpace(spoken))
            {
                NotificationManager?.Show(new Notification("Nothing to record", $"There are no {name} to record."),
                    NotificationType.Information);
                return;
            }

            RestoreMainWindowForDialog(lifetime);

            var window = _windowFactory.CreateVoiceRecordAtisDialog();
            if (window.DataContext is not VoiceRecordAtisDialogViewModel vm)
                return;

            vm.SpokenTextSource = this;
            vm.ScriptHeader = notams ? "NOTAMs Script:" : "Airport Conditions Script:";
            vm.MinimumRecordingDuration = TimeSpan.Zero;
            vm.TextScript = spoken;
            window.Topmost = lifetime.MainWindow!.Topmost;

            var existing = notams ? _recordedNotams : _recordedAirportConditions;
            if (existing != null)
            {
                vm.SetPreviousRecording(existing.Pcm);
            }

            if (!await window.ShowDialog<bool>(lifetime.MainWindow) || vm.AudioBuffer.Length == 0)
                return;

            SetRecordedSection(notams, new RecordedSection(vm.AudioBuffer, spoken));
            await RequestVoiceAtis(CancellationToken.None);
        }
        catch (Exception e)
        {
            Log.Error(e, "HandleRecordSection Exception");
            NotificationManager?.Show(new Notification("Record Error", e.Message), NotificationType.Error);
        }
    }

    /// <summary>
    /// Gets the recordings that still match what the ATIS would say, dropping any that no longer do.
    /// </summary>
    private async Task<VoiceSectionRecordings?> GetCurrentSectionRecordings(CancellationToken cancellationToken)
    {
        if (_recordedAirportConditions == null && _recordedNotams == null)
            return null;

        var sections = await _atisBuilder.BuildVoiceSectionText(AtisStation, SelectedAtisPreset!, AtisLetter,
            _decodedMetar!, cancellationToken);

        // A changed section no longer matches its recording, so discard it.
        if (_recordedAirportConditions != null && _recordedAirportConditions.SpokenText != sections.AirportConditions)
        {
            Dispatcher.UIThread.Post(() => SetRecordedSection(notams: false, null));
            _recordedAirportConditions = null;
        }

        if (_recordedNotams != null && _recordedNotams.SpokenText != sections.Notams)
        {
            Dispatcher.UIThread.Post(() => SetRecordedSection(notams: true, null));
            _recordedNotams = null;
        }

        return _recordedAirportConditions == null && _recordedNotams == null
            ? null
            : new VoiceSectionRecordings(_recordedAirportConditions?.Pcm, _recordedNotams?.Pcm);
    }

    private async Task HandleVoiceRecordAtisCommand()
    {
        try
        {
            if (SelectedAtisPreset == null || _networkConnection == null || _voiceServerConnection == null ||
                _decodedMetar == null)
                return;

            // Cancel previous request
            await _voiceRecordAtisCts.CancelAsync();
            _voiceRecordAtisCts = new CancellationTokenSource();
            var localToken = _voiceRecordAtisCts;

            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
            {
                if (lifetime.MainWindow == null)
                    return;

                RestoreMainWindowForDialog(lifetime);

                var window = _windowFactory.CreateVoiceRecordAtisDialog();
                if (window.DataContext is VoiceRecordAtisDialogViewModel vm)
                {
                    // Show the airport name in the recording script so the identifier is easier to read aloud.
                    string? WithAirportName(string? script) =>
                        string.IsNullOrEmpty(script) || string.IsNullOrEmpty(_atisStationAirport.Name)
                            ? script
                            : Regex.Replace(script, $@"(?<![\w\d]){Regex.Escape(_atisStationAirport.Id)}(?![\w\d])",
                                _atisStationAirport.Name.Replace("$", "$$"), RegexOptions.IgnoreCase);

                    vm.SpokenTextSource = this;
                    window.Topmost = lifetime.MainWindow.Topmost;

                    // Allow the previously saved recording to be reviewed with the Listen button.
                    if (_lastRecordedAtisAudio != null)
                    {
                        vm.SetPreviousRecording(_lastRecordedAtisAudio);
                    }

                    // Open the dialog right away and fetch the script after, so a slow preset (e.g. an
                    // external ATIS generator) doesn't leave the user staring at nothing while it loads.
                    vm.IsScriptLoading = true;
                    var dialogTask = window.ShowDialog<bool>(lifetime.MainWindow);

                    string? textAtis = null;
                    try
                    {
                        textAtis = await _atisBuilder.BuildTextAtis(AtisStation, SelectedAtisPreset, AtisLetter,
                            _decodedMetar, localToken.Token);
                        vm.TextScript = WithAirportName(textAtis);

                        // The voice script is optional; the text script remains available if it can't be built.
                        try
                        {
                            vm.VoiceScript = WithAirportName(await _atisBuilder.BuildVoiceScript(AtisStation,
                                SelectedAtisPreset, AtisLetter, _decodedMetar, localToken.Token));
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            Log.Warning(ex, "Unable to build voice script for the record ATIS dialog");
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        // Another request came in (e.g. the user switched stations), so this dialog is stale.
                        // Close it instead of leaving it stuck on the loading spinner.
                        window.Close(false);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // Leave the dialog open so the user can see what went wrong and retry, rather than
                        // having it vanish on them.
                        Log.Warning(ex, "Unable to load the ATIS script for the record ATIS dialog");
                        vm.ScriptLoadError = $"Couldn't load the ATIS script: {ex.Message}";
                    }
                    finally
                    {
                        vm.IsScriptLoading = false;
                    }

                    if (await dialogTask)
                    {
                        // Saving the recording acknowledges the new ATIS letter.
                        IsNewAtis = false;

                        try
                        {
                            TextAtis = textAtis;
                            AtisStation.AtisLetter = AtisLetter;

                            // Publish the ATIS to the hub
                            await PublishAtisToHub();

                            // Notify all subscribed users about the new ATIS update
                            _networkConnection.SendSubscriberNotification(AtisLetter);

                            // Update IDS
                            await _atisBuilder.UpdateIds(AtisStation, SelectedAtisPreset, AtisLetter,
                                localToken.Token);

                            // Generate DTO with ATIS audio and transceiver data
                            var dto = AtisBotUtils.CreateAtisBotDto(vm.AudioBuffer, AtisStation.Frequency,
                                _atisStationAirport.Latitude, _atisStationAirport.Longitude, TransceiverHeightM);

                            // Send the DTO to the voice server
                            await _voiceServerConnection.AddOrUpdateBot(_networkConnection.Callsign, dto,
                                localToken.Token);

                            _lastRecordedAtisAudio = vm.AudioBuffer;
                            RecordedAtisState = RecordedAtisState.Connected;
                            StopUnrecordedAtisTimer();
                        }
                        catch (OperationCanceledException)
                        {
                            // Swallow cancellation, since it is expected behavior
                        }
                        catch (Exception ex)
                        {
                            Log.Error(ex, "Error in voice ATIS update");

                            NotificationManager?.Show(
                                new Notification("Voice ATIS Error", ex.Message),
                                type: NotificationType.Error,
                                expiration: TimeSpan.Zero
                            );

                            await Disconnect();
                            NativeAudio.EmitSound(SoundType.Error);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Swallow cancellation, since it is expected behavior
        }
        catch (Exception e)
        {
            Log.Error(e, "HandleVoiceRecordAtisCommand Exception");

            NotificationManager?.Show(
                new Notification("Voice Record ATIS Error", e.Message),
                type: NotificationType.Error,
                expiration: TimeSpan.Zero
            );

            Dispatcher.UIThread.Post(() =>
            {
                Wind = null;
                Altimeter = null;
                Metar = null;
                ObservationTime = null;
            });
        }
    }

    private async Task HandleNetworkStatusChanged(NetworkConnectionStatus status)
    {
        try
        {
            if (_voiceServerConnection == null || _networkConnection == null)
                return;

            await PublishAtisToWebsocket();

            switch (status)
            {
                case NetworkConnectionStatus.Connected:
                    await ConnectToVoiceServer();
                    StartUnrecordedAtisTimer();
                    break;
                case NetworkConnectionStatus.Disconnected:
                    StopUnrecordedAtisTimer();
                    _lastBuiltAtisHubKey = null;
                    await DisconnectFromVoiceServer();

                    // Reset airport and NOTAM textboxes
                    PopulateNotams(true);
                    PopulateAirportConditions(true);
                    break;
                case NetworkConnectionStatus.Connecting:
                case NetworkConnectionStatus.Observer:
                    break;
                default:
                    throw new ApplicationException("Unknown network connection status: " + status);
            }
        }
        catch (Exception e)
        {
            Log.Error(e, "HandleNetworkStatusChanged Exception");

            NotificationManager?.Show(
                new Notification("Error", e.Message),
                type: NotificationType.Error,
                expiration: TimeSpan.Zero
            );

            Dispatcher.UIThread.Post(() =>
            {
                Wind = null;
                Altimeter = null;
                Metar = null;
                ObservationTime = null;
            });
        }
    }

    private async Task ConnectToVoiceServer()
    {
        try
        {
            if (_voiceServerConnection != null)
            {
                await _voiceServerConnection.Connect();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "HandleConnectedStatus Exception");
            NotificationManager?.Show(
                new Notification("Error", ex.Message),
                type: NotificationType.Error,
                expiration: TimeSpan.Zero
            );
        }
    }

    private async Task DisconnectFromVoiceServer()
    {
        if (_voiceServerConnection == null)
            return;

        try
        {
            if (NetworkConnectionStatus == NetworkConnectionStatus.Connected)
            {
                await _voiceServerConnection.RemoveBot(_networkConnection?.Callsign);

                await _atisHubConnection.DisconnectAtis(new AtisHubDto(AtisStation.Identifier, AtisStation.AtisType,
                    AtisLetter));
            }

            _voiceServerConnection?.Disconnect();

            // Dispose of the ATIS publish timer to stop further publishing.
            if (_publishAtisTimer != null)
            {
                await _publishAtisTimer.DisposeAsync();
            }

            _publishAtisTimer = null;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error disconnecting from voice server");
            NotificationManager?.Show(
                new Notification("Voice Server Error", ex.Message),
                type: NotificationType.Error,
                expiration: TimeSpan.Zero
            );
        }
    }

    private async Task HandleNetworkConnect()
    {
        try
        {
            if (_appConfig.ConfigRequired)
            {
                PublishConnectionError(ConnectionErrorReason.ConfigurationRequired,
                    "The VATSIM user ID, password, and real name have not been set.");

                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                {
                    if (lifetime.MainWindow == null)
                        return;

                    if (await MessageBox.ShowDialog(lifetime.MainWindow,
                            $"It looks like you haven't set your VATSIM user ID, password, and real name yet. Would you like to set them now?",
                            "Confirm", MessageBoxButton.YesNo, MessageBoxIcon.Information) == MessageBoxResult.Yes)
                    {
                        EventBus.Instance.Publish(new OpenGenerateSettingsDialog());
                    }
                }

                return;
            }

            if (_networkConnection == null)
                return;

            if (_networkConnection.IsConnected)
            {
                await Disconnect();
                return;
            }

            try
            {
                // Have the hub check the user's ATIS limit now, instead of at the first publish after connecting.
                if (!await TryReserveHubSlot())
                    return;

                NetworkConnectionStatus = NetworkConnectionStatus.Connecting;

                // Fetch the real-world ATIS letter if the user has enabled this option.
                var letterSynced = false;
                if (_websocketSyncAtisLetter || _appConfig.AutoFetchAtisLetter)
                {
                    letterSynced = await SyncAtisLetter();
                }

                if (!letterSynced && AtisStation.RandomizeAtisLetterOnConnect)
                {
                    var range = AtisStation.CodeRange;
                    AtisLetter = (char)Random.Shared.Next(range.Low, range.High + 1);
                }

                AlignLinkedAtisLetter();

                await _networkConnection.Connect();
            }
            catch (Exception e)
            {
                Log.Error(e, "HandleNetworkConnect Exception");
                NativeAudio.EmitSound(SoundType.Error);
                NotificationManager?.Show(new Notification("Error", e.Message), NotificationType.Error);
                PublishConnectionError(ConnectionErrorReason.ConnectionFailed, e.Message);
                await Disconnect();
            }
        }
        catch (Exception e)
        {
            Log.Error(e, "HandleNetworkConnect Exception");
            NotificationManager?.Show(new Notification("Error", e.Message), NotificationType.Error);
            Dispatcher.UIThread.Post(() =>
            {
                Wind = null;
                Altimeter = null;
                Metar = null;
                ObservationTime = null;
            });
        }
    }

    private void OnNetworkConnectionFailed(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            NetworkConnectionStatus = NetworkConnectionStatus.Disconnected;
            Metar = null;
            Wind = null;
            ObservationTime = null;
            Altimeter = null;
        });
        NativeAudio.EmitSound(SoundType.Error);
        PublishConnectionError(ConnectionErrorReason.ConnectionFailed, "Unable to connect to the network.");
    }

    private void OnNetworkErrorReceived(object? sender, NetworkErrorReceived e)
    {
        NotificationManager?.Show(new Notification("Network Error", e.Error), NotificationType.Error);
        NativeAudio.EmitSound(SoundType.Error);
        PublishConnectionError(ConnectionErrorReason.NetworkError, e.Error);
    }

    // Connection errors are shown as notifications in this window, which a websocket client cannot see.
    private void PublishConnectionError(ConnectionErrorReason reason, string message)
    {
        _websocketService.SendConnectionErrorAsync(ConnectionErrorMessage.FromStation(AtisStation, reason, message))
            .SafeFireAndForget(onException: ex => Log.Error(ex, "Failed to publish connection error"));
    }

    private void OnNetworkConnected(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            NetworkConnectionStatus = NetworkConnectionStatus.Connected;
            IsNewAtis = false; // Reset to avoid flashing ATIS letter

            PopulateAirportConditions(true);
            PopulateNotams(true);
        });
    }

    private void OnNetworkDisconnected(object? sender, NetworkDisconnectedReceived e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (NetworkConnectionStatus == NetworkConnectionStatus.Connected)
            {
                Disconnect().SafeFireAndForget();
            }

            NetworkConnectionStatus = NetworkConnectionStatus.Disconnected;
            Metar = null;
            Wind = null;
            ObservationTime = null;
            Altimeter = null;
            IsNewAtis = false;

            if (e.CallsignInuse)
            {
                // Reset selected preset
                _previousAtisPreset = null;
                SelectedAtisPreset = null;

                // Subscribe to ATIS again if we were disconnected due to duplicate callsign
                SubscribeToAtis();
            }
        });
    }

    private async void OnChangeServerReceived(object? sender, ClientEventArgs<string> e)
    {
        try
        {
            // Move to the new server in place. Disconnecting and connecting again would run the full disconnect
            // handling (voice server, hub, IDS, status) concurrently with the new connection.
            if (_networkConnection != null)
            {
                Log.Information("Server change requested: {Server}", e.Value);
                await _networkConnection.ChangeServer(e.Value);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to change server");
            NotificationManager?.Show(new Notification("Error", ex.Message), NotificationType.Error);
            await Disconnect();
        }
    }

    private async void OnMetarResponseReceived(object? sender, MetarResponseReceived e)
    {
        try
        {
            // The network METAR always supersedes a manual override.
            _networkMetar = e.Metar;
            _overrideMetar = null;
            await Dispatcher.UIThread.InvokeAsync(() => IsMetarOverridden = false);
            await ProcessMetarResponseAsync(e);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "OnMetarResponseReceived Exception");
        }
    }

    private void HandleOverrideMetar()
    {
        IsMetarInputMode = true;
    }

    private async Task HandleRevertMetarOverride()
    {
        if (_networkMetar == null)
            return;

        _overrideMetar = null;
        IsMetarOverridden = false;
        await ProcessMetarResponseAsync(new MetarResponseReceived(_networkMetar, true), userInitiated: true);
    }

    private async Task ProcessMetarResponseAsync(MetarResponseReceived e, bool userInitiated = false)
    {
        try
        {
            if (_voiceServerConnection == null || _networkConnection == null)
                return;

            if (SelectedAtisPreset == null)
                return;

            if (NetworkConnectionStatus != NetworkConnectionStatus.Connected)
                return;

            // Cancel previous request
            await _processMetarCts.CancelAsync();
            _processMetarCts = new CancellationTokenSource();
            var localToken = _processMetarCts;

            if (e.IsNewMetar)
            {
                IsNewAtis = false;
                if (!userInitiated && !_appConfig.MuteOwnAtisUpdateSound && IsVisibleOnMiniWindow)
                {
                    NativeAudio.EmitSound(SoundType.Notification);
                }

                await AcknowledgeOrIncrementAtisLetterCommand.Execute();
                IsNewAtis = true;

                if (userInitiated)
                {
                    // The user made this change themselves, so only flash the letter briefly.
                    Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(
                        _ => Dispatcher.UIThread.Post(() => IsNewAtis = false),
                        TaskScheduler.Default).SafeFireAndForget();
                }

                if (!AtisStation.AtisVoice.IsAutomatic)
                {
                    RecordedAtisState = RecordedAtisState.Expired;
                }
            }

            if (_websocketSyncAtisLetter)
            {
                await SyncAtisLetter();
            }

            // Save the decoded metar so its individual properties can be sent to clients
            // connected via the websocket.
            _decodedMetar = e.Metar;
            Dispatcher.UIThread.Post(() => RefreshConditionalDefinitions(rebuildAtis: false, announce: e.IsNewMetar));

            try
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    Metar = e.Metar.RawMetar?.ToUpperInvariant();
                    Altimeter = e.Metar.Pressure?.Value?.ActualUnit == Value.Unit.HectoPascal
                        ? "Q" + e.Metar.Pressure?.Value?.ActualValue.ToString("0000")
                        : "A" + e.Metar.Pressure?.Value?.ActualValue.ToString("0000");
                    Wind = e.Metar.SurfaceWind?.RawValue;
                    ObservationTime = e.Metar.Time;
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to update METAR properties.");
                throw;
            }

            if (AtisStation.AtisVoice.IsAutomatic)
            {
                try
                {
                    // Prevent duplicate subscriber notifications.
                    // Send notification only when the initial METAR is received upon first connection.
                    await BuildAtis(localToken.Token, notifySubscribers: !e.IsNewMetar);
                }
                catch (OperationCanceledException)
                {
                    // Swallow cancellation, since it is expected behavior
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "OnMetarResponseReceived Exception");
                    NotificationManager?.Show(new Notification("Error", ex.Message), NotificationType.Error);
                    await Disconnect();
                    NativeAudio.EmitSound(SoundType.Error);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "OnMetarResponseReceived Exception");
            NotificationManager?.Show(new Notification("Error", ex.Message), NotificationType.Error);
            Dispatcher.UIThread.Post(() =>
            {
                Wind = null;
                Altimeter = null;
                Metar = null;
                ObservationTime = null;
            });
        }
    }

    /// <summary>
    /// Publishes the current ATIS information to connected websocket clients.
    /// </summary>
    /// <param name="session">The connected client to publish the data to.
    /// If omitted or null, the data is broadcast to all connected clients.</param>
    /// <returns>A task.</returns>
    private async Task PublishAtisToWebsocket(ClientMetadata? session = null)
    {
        var airportConditions = await Dispatcher.UIThread.InvokeAsync(() => AirportConditionsTextDocument?.Text);
        var notams = await Dispatcher.UIThread.InvokeAsync(() => NotamsTextDocument?.Text);
        var ceilingLayer = AtisStation.AtisFormat.GetCeilingLayer(_decodedMetar?.Clouds);

        await _websocketService.SendAtisMessageAsync(session,
            new AtisMessage.AtisMessageValue
            {
                Id = AtisStation.Id,
                Station = AtisStation.Identifier,
                AtisType = AtisStation.AtisType,
                AtisLetter = AtisLetter,
                Metar = Metar?.Trim(),
                Wind = Wind?.Trim(),
                Altimeter = Altimeter?.Trim(),
                TextAtis = AtisStation.TextAtis,
                AirportConditions = airportConditions?.Trim(),
                Notams = notams?.Trim(),
                IsNewAtis = IsNewAtis,
                NetworkConnectionStatus = NetworkConnectionStatus,
                Pressure = _decodedMetar?.Pressure?.Value ?? null,
                Ceiling = ceilingLayer?.BaseHeight ?? null,
                PrevailingVisibility = _decodedMetar?.Visibility?.PrevailingVisibility ?? null
            });
    }

    private async Task PublishAtisToHub()
    {
        // Publish ATIS immediately
        await PublishAtis();

        // Dispose of the existing timer to start a new one.
        if (_publishAtisTimer != null)
        {
            await _publishAtisTimer.DisposeAsync();
        }

        _publishAtisTimer = null;

        // Set up a new timer to re-publish ATIS every 3 minutes.
        // The Timer callback uses an async void method to handle exceptions explicitly.
        _publishAtisTimer = new Timer(PublishAtisTimerCallback, null, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(3));
    }

    private void StartUnrecordedAtisTimer()
    {
        StopUnrecordedAtisTimer();

        if (AtisStation.AtisVoice.IsAutomatic || !AtisStation.AtisVoice.DisconnectIfUnrecorded ||
            RecordedAtisState == RecordedAtisState.Connected)
            return;

        _unrecordedAtisTimer = new Timer(UnrecordedAtisTimerCallback, null, UnrecordedAtisTimeout,
            Timeout.InfiniteTimeSpan);
    }

    private void StopUnrecordedAtisTimer()
    {
        _unrecordedAtisTimer?.Dispose();
        _unrecordedAtisTimer = null;
    }

    private async void UnrecordedAtisTimerCallback(object? state)
    {
        try
        {
            // Disconnecting updates UI-bound properties.
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (NetworkConnectionStatus != NetworkConnectionStatus.Connected ||
                    RecordedAtisState == RecordedAtisState.Connected)
                    return;

                Log.Information("{Callsign} was not recorded within {Minutes} minutes, disconnecting",
                    _networkConnection?.Callsign, UnrecordedAtisTimeout.TotalMinutes);

                NotificationManager?.Show(
                    new Notification("Voice ATIS Disconnected",
                        $"{_networkConnection?.Callsign} was disconnected because it was not recorded within " +
                        $"{UnrecordedAtisTimeout.TotalMinutes} minutes."),
                    type: NotificationType.Warning,
                    expiration: TimeSpan.Zero
                );

                await Disconnect();
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to disconnect unrecorded voice ATIS");
        }
    }

    private async void PublishAtisTimerCallback(object? state)
    {
        try
        {
            await PublishAtis();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to publish ATIS to hub");
        }
    }

    private async Task PublishAtis()
    {
        try
        {
            // Retrieve the values on the UI thread.
            var airportConditions = await Dispatcher.UIThread.InvokeAsync(() => AirportConditionsTextDocument?.Text);
            var notams = await Dispatcher.UIThread.InvokeAsync(() => NotamsTextDocument?.Text);

            await _atisHubConnection.PublishAtis(new AtisHubDto(AtisStation.Identifier, AtisStation.AtisType,
                AtisLetter, Metar?.Trim(), Wind?.Trim(), Altimeter?.Trim(), airportConditions?.Trim(), notams?.Trim(),
                AtisStation.TextAtis?.Trim()));
        }
        catch (HubException ex) when (ex.Message.Contains(AtisHubConnection.AtisLimitExceededMarker))
        {
            // The hub enforces the limit per VATSIM user, so it also catches what the local count misses.
            Log.Warning(ex, "AtisHub rejected the ATIS: too many ATIS connections for this user");

            // Publishing runs off the UI thread, but disconnecting updates UI-bound properties.
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (NetworkConnectionStatus != NetworkConnectionStatus.Connected)
                    return;

                NotifyTooManyConnections();
                await Disconnect();
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to publish ATIS to hub");
        }
    }

    private async Task<bool> TryReserveHubSlot()
    {
        try
        {
            await _atisHubConnection.ReserveAtis(new AtisHubDto(AtisStation.Identifier, AtisStation.AtisType,
                AtisLetter));
        }
        catch (HubException ex) when (ex.Message.Contains(AtisHubConnection.AtisLimitExceededMarker))
        {
            Log.Warning(ex, "AtisHub rejected the ATIS: too many ATIS connections for this user");
            NotifyTooManyConnections();
            return false;
        }
        catch (HubException ex) when (ex.Message.Contains("Method does not exist"))
        {
            // A hub that predates ReserveAtis is reachable but cannot enforce the limit; let the station connect.
            Log.Warning(ex, "The hub does not support ReserveAtis");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Could not reserve an ATIS slot on the hub");
            const string message = "Unable to reach the ATIS hub. Check your connection and try again.";
            NotificationManager?.Show(new Notification("ATIS Hub Unavailable", message), NotificationType.Error);
            NativeAudio.EmitSound(SoundType.Error);
            PublishConnectionError(ConnectionErrorReason.ConnectionFailed, message);
            return false;
        }

        return true;
    }

    private void NotifyTooManyConnections()
    {
        const string message = "You've exceeded the maximum number of allowed ATIS connections.";
        NotificationManager?.Show(
            new Notification("Too Many ATIS Connections", message),
            type: NotificationType.Warning,
            expiration: TimeSpan.FromSeconds(15)
        );
        NativeAudio.EmitSound(SoundType.Error);
        PublishConnectionError(ConnectionErrorReason.TooManyConnections, message);
    }

    private async Task HandleSelectedAtisPresetChanged(AtisPreset? preset)
    {
        try
        {
            if (preset == null || _voiceServerConnection == null)
                return;

            await _selectedPresetCts.CancelAsync();
            _selectedPresetCts = new CancellationTokenSource();
            var localToken = _selectedPresetCts;

            if (preset != _previousAtisPreset)
            {
                // Auto-fetched D-ATIS text is never persisted, so there is nothing to save when leaving it.
                var leavingAutoFetchedDatis = _appConfig.AutoFetchDatis && _previousAtisPreset != null &&
                                              string.Equals(_previousAtisPreset.Name, "D-ATIS",
                                                  StringComparison.OrdinalIgnoreCase);

                if (_previousAtisPreset != null && !leavingAutoFetchedDatis &&
                    (HasUnsavedNotams || HasUnsavedAirportConditions))
                {
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                    {
                        if (lifetime.MainWindow == null)
                            return;

                        if (await MessageBox.ShowDialog(lifetime.MainWindow,
                                "You have unsaved Airport Conditions or NOTAMs. Would you like to save them first?",
                                "Confirm", MessageBoxButton.YesNo, MessageBoxIcon.Information) == MessageBoxResult.Yes)
                        {
                            ApplyAirportConditionsCommand.Execute(true).Subscribe();
                            ApplyNotamsCommand.Execute(true).Subscribe();
                        }
                    }
                }

                // Stop D-ATIS monitoring if the previous preset was D-ATIS
                if (_previousAtisPreset != null &&
                    string.Equals(_previousAtisPreset.Name, "D-ATIS", StringComparison.OrdinalIgnoreCase))
                {
                    _datisRepository.RemoveStation(AtisStation.Id);
                }

                SelectedAtisPreset = preset;
                _previousAtisPreset = preset;

                PopulateAirportConditions(presetChanged: true);
                PopulateNotams(presetChanged: true);
                _activeStaticDefinitionsKey = string.Join("|", GetActiveStaticDefinitionTexts());

                HasUnsavedNotams = false;
                HasUnsavedAirportConditions = false;

                // Start D-ATIS monitoring if the setting is enabled and the new preset is D-ATIS
                if (_appConfig.AutoFetchDatis &&
                    string.Equals(preset.Name, "D-ATIS", StringComparison.OrdinalIgnoreCase))
                {
                    _datisRepository.MonitorStation(AtisStation);
                }

                if (NetworkConnectionStatus != NetworkConnectionStatus.Connected || _networkConnection == null)
                    return;

                if (_decodedMetar == null)
                    return;

                await BuildAtis(localToken.Token, notifySubscribers: false);
            }
        }
        catch (OperationCanceledException)
        {
            // Swallow cancellation, since it is expected behavior
        }
        catch (Exception e)
        {
            Log.Error(e, "HandleSelectedAtisPresetChanged Exception");
            NotificationManager?.Show(new Notification("Error", e.Message), NotificationType.Error);
            Dispatcher.UIThread.Post(() =>
            {
                Wind = null;
                Altimeter = null;
                Metar = null;
                ObservationTime = null;
            });
        }
    }

    private async Task RequestVoiceAtis(CancellationToken cancellationToken)
    {
        if (SelectedAtisPreset == null)
            return;

        if (_decodedMetar == null || _voiceServerConnection == null || _networkConnection == null)
            return;

        if (AtisStation.AtisVoice.IsAutomatic)
        {
            await Task.Run(async () =>
            {
                await _voiceRequestLock.WaitAsync(cancellationToken);
                try
                {
                    var recordings = await GetCurrentSectionRecordings(cancellationToken);
                    var voiceAtis = await _atisBuilder.BuildVoiceAtis(AtisStation, SelectedAtisPreset, AtisLetter,
                        _decodedMetar, cancellationToken, recordings: recordings);

                    if (voiceAtis.AudioBytes != null)
                    {
                        var dto = AtisBotUtils.CreateAtisBotDto(voiceAtis.AudioBytes, AtisStation.Frequency,
                            _atisStationAirport.Latitude, _atisStationAirport.Longitude, TransceiverHeightM);

                        await _voiceServerConnection.AddOrUpdateBot(_networkConnection.Callsign, dto, cancellationToken);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Task was canceled, ignore
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Error processing voice ATIS request");
                }
                finally
                {
                    _voiceRequestLock.Release();
                }
            }, cancellationToken);
        }
    }

    private bool HasStationConditions()
    {
        return StaticDefinitionFilter.HasConditions(AtisStation.NotamDefinitions) ||
               StaticDefinitionFilter.HasConditions(AtisStation.AirportConditionDefinitions);
    }

    private bool HasTimeConditions()
    {
        return StaticDefinitionFilter.HasTimeConditions(AtisStation.NotamDefinitions) ||
               StaticDefinitionFilter.HasTimeConditions(AtisStation.AirportConditionDefinitions);
    }

    private void MonitorOnlineControllersIfNeeded()
    {
        if (HasStationConditions())
        {
            _vatsimDataService.Monitor();
        }

        // A time range changes what applies without any controller or METAR change, so check again as time passes.
        if (HasTimeConditions())
        {
            _timeConditionTimer ??= CreateTimeConditionTimer();
            _timeConditionTimer.Start();
        }
        else
        {
            _timeConditionTimer?.Stop();
        }
    }

    private DispatcherTimer CreateTimeConditionTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TimeConditionIntervalSeconds) };
        timer.Tick += (_, _) => RefreshConditionalDefinitions(rebuildAtis: true);
        return timer;
    }

    private bool HasWeatherConditions()
    {
        return StaticDefinitionFilter.HasWeatherConditions(AtisStation.NotamDefinitions) ||
               StaticDefinitionFilter.HasWeatherConditions(AtisStation.AirportConditionDefinitions);
    }

    private IReadOnlyList<string> GetActiveStaticDefinitionTexts()
    {
        var online = _vatsimDataService.OnlineControllers;
        return
            StaticDefinitionFilter.GetActive(
                    AtisStation.NotamDefinitions, online, _decodedMetar, AtisStation.AtisFormat,
                    forced: AtisStation.ForcedDefinitions, ordinalOverrides: AtisStation.OrdinalOverrides,
                    hidden: AtisStation.HiddenDefinitions, runways: ActiveRunways.From(SelectedAtisPreset))
                .Concat(StaticDefinitionFilter.GetActive(
                    AtisStation.AirportConditionDefinitions, online, _decodedMetar, AtisStation.AtisFormat,
                    forced: AtisStation.ForcedDefinitions, ordinalOverrides: AtisStation.OrdinalOverrides,
                    hidden: AtisStation.HiddenDefinitions, runways: ActiveRunways.From(SelectedAtisPreset)))
                .Select(x => x.Text)
                .ToList();
    }

    private void RefreshConditionalDefinitions(bool rebuildAtis, bool force = false, bool announce = false)
    {
        if (!force && !HasStationConditions() && !HasWeatherConditions() && AtisStation.OrdinalOverrides.Count == 0)
            return;

        // Only refresh when the controllers coming or going actually changed what this station says.
        var texts = GetActiveStaticDefinitionTexts();
        var key = string.Join("|", texts);
        if (key == _activeStaticDefinitionsKey)
            return;

        var previousTexts = _activeStaticDefinitionTexts;
        _activeStaticDefinitionTexts = texts;
        _activeStaticDefinitionsKey = key;

        // A change the user made by hand needs no announcement. A new METAR already advances the letter, so
        // that case only gets the notification.
        if (rebuildAtis && !force)
            AnnounceConditionalChange(previousTexts, texts, advanceLetter: true);
        else if (announce)
            AnnounceConditionalChange(previousTexts, texts, advanceLetter: false);

        if (NetworkConnectionStatus != NetworkConnectionStatus.Observer)
        {
            PopulateNotams();
            PopulateAirportConditions();
        }

        if (!rebuildAtis)
            return;

        _buildAtisCts.Cancel();
        _buildAtisCts = new CancellationTokenSource();
        var localToken = _buildAtisCts.Token;

        BuildAtis(localToken, notifySubscribers: false).SafeFireAndForget(onException: exception =>
        {
            Log.Error(exception, "BuildAtis Exception after conditional definitions changed");
        });
    }

    private void AnnounceConditionalChange(
        IReadOnlyList<string> previous, IReadOnlyList<string> current, bool advanceLetter)
    {
        if (NetworkConnectionStatus != NetworkConnectionStatus.Connected)
            return;

        var shown = current.Except(previous).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var hidden = previous.Except(current).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        if (shown.Count == 0 && hidden.Count == 0)
            return;

        if (_appConfig.ShowConditionalChangeNotification)
        {
            var lines = shown.Select(x => "Added: " + Truncate(x)).Concat(hidden.Select(x => "Removed: " + Truncate(x)));
            NotificationManager?.Show(
                new Notification("ATIS Updated", string.Join(Environment.NewLine, lines)),
                NotificationType.Information,
                TimeSpan.FromSeconds(10));
        }

        if (!advanceLetter)
            return;

        if (!_appConfig.MuteOwnAtisUpdateSound && IsVisibleOnMiniWindow)
        {
            NativeAudio.EmitSound(SoundType.Notification);
        }

        IsNewAtis = false;
        AcknowledgeOrIncrementAtisLetter();
        IsNewAtis = true;

        if (!AtisStation.AtisVoice.IsAutomatic)
        {
            RecordedAtisState = RecordedAtisState.Expired;
        }

        return;

        static string Truncate(string text)
        {
            var single = text.ReplaceLineEndings(" ").Trim();
            return single.Length > 80 ? single[..80] + "..." : single;
        }
    }

    private void PopulateNotams(bool presetChanged = false)
    {
        if (NotamsTextDocument == null || SelectedAtisPreset == null)
            return;

        // Retrieve and sort enabled NOTAMs by their ordinal value.
        var staticDefinitions = StaticDefinitionFilter.GetActive(
            AtisStation.NotamDefinitions, _vatsimDataService.OnlineControllers, _decodedMetar, AtisStation.AtisFormat,
            forced: AtisStation.ForcedDefinitions, ordinalOverrides: AtisStation.OrdinalOverrides, hidden: AtisStation.HiddenDefinitions,
            runways: ActiveRunways.From(SelectedAtisPreset));

        // Get user entered free-text before refreshing, in case the user entered new text, and it's not saved.
        if (!presetChanged)
        {
            var readonlySegment = ReadOnlyNotams.FirstSegment;
            if (readonlySegment != null)
            {
                _previousFreeTextNotams = readonlySegment.StartOffset > 0
                    ? NotamsTextDocument.Text[..readonlySegment.StartOffset]
                    : NotamsTextDocument.Text[readonlySegment.Length..];
            }
        }
        else
        {
            _previousFreeTextNotams = "";
        }

        ReadOnlyNotams.Clear();
        NotamsTextDocument.Text = "";
        _notamFreeTextOffset = 0;

        // The separator is only added after the last static definition when free text follows it.
        var freeTextFollows = AtisStation.NotamsBeforeFreeText &&
                              (!string.IsNullOrWhiteSpace(_previousFreeTextNotams) || !string.IsNullOrWhiteSpace(SelectedAtisPreset.Notams));
        var staticDefinitionsString = StaticDefinitionJoiner.Join(
            staticDefinitions, AtisStation.NotamsSeparator, trimTrailingPeriod: true, terminate: !freeTextFollows);

        // Insert static definitions before free-text
        if (AtisStation.NotamsBeforeFreeText)
        {
            if (staticDefinitions.Count > 0)
            {
                if (freeTextFollows)
                {
                    staticDefinitionsString += StaticDefinitionJoiner.Normalize(AtisStation.NotamsSeparator);
                }

                // Insert static definitions
                NotamsTextDocument.Insert(0, staticDefinitionsString);

                // Mark static definitions segment as readonly
                ReadOnlyNotams.Add(new TextSegment { StartOffset = 0, Length = staticDefinitionsString.Length });

                _notamFreeTextOffset = staticDefinitionsString.Length;
            }

            // Insert free-text after static definitions
            if (!string.IsNullOrEmpty(_previousFreeTextNotams))
            {
                NotamsTextDocument.Insert(_notamFreeTextOffset, _previousFreeTextNotams.Trim());
            }
            else if (!string.IsNullOrEmpty(SelectedAtisPreset.Notams))
            {
                NotamsTextDocument.Insert(_notamFreeTextOffset, SelectedAtisPreset.Notams);
            }
        }
        else
        {
            var textToInsert = !string.IsNullOrEmpty(_previousFreeTextNotams)
                ? _previousFreeTextNotams.Trim()
                : SelectedAtisPreset?.Notams?.Trim();

            if (!string.IsNullOrEmpty(textToInsert))
            {
                var hasStaticDefinitions = staticDefinitions.Count > 0;
                NotamsTextDocument.Insert(0, hasStaticDefinitions ? textToInsert + " " : textToInsert);
                _notamFreeTextOffset = textToInsert.Length + (hasStaticDefinitions ? 1 : 0);
            }

            // Insert static definitions after free-text
            if (staticDefinitions.Count > 0)
            {
                NotamsTextDocument.Insert(_notamFreeTextOffset, staticDefinitionsString);

                // Mark static definitions segment as readonly
                ReadOnlyNotams.Add(new TextSegment
                {
                    StartOffset = _notamFreeTextOffset, Length = staticDefinitionsString.Length
                });
            }
        }
    }

    private void PopulateAirportConditions(bool presetChanged = false)
    {
        if (AirportConditionsTextDocument == null || SelectedAtisPreset == null)
            return;

        // Retrieve and sort enabled static airport conditions by their ordinal value.
        var staticDefinitions = StaticDefinitionFilter.GetActive(
            AtisStation.AirportConditionDefinitions, _vatsimDataService.OnlineControllers, _decodedMetar,
            AtisStation.AtisFormat, forced: AtisStation.ForcedDefinitions, ordinalOverrides: AtisStation.OrdinalOverrides, hidden: AtisStation.HiddenDefinitions,
            runways: ActiveRunways.From(SelectedAtisPreset));

        // Get user entered free-text before refreshing, in case the user entered new text, and it's not saved.
        if (!presetChanged)
        {
            var readonlySegment = ReadOnlyAirportConditions.FirstSegment;
            if (readonlySegment != null)
            {
                _previousFreeTextAirportConditions = readonlySegment.StartOffset > 0
                    ? AirportConditionsTextDocument.Text[..readonlySegment.StartOffset]
                    : AirportConditionsTextDocument.Text[readonlySegment.Length..];
            }
        }
        else
        {
            _previousFreeTextAirportConditions = "";
        }

        ReadOnlyAirportConditions.Clear();
        AirportConditionsTextDocument.Text = "";
        _airportConditionsFreeTextOffset = 0;

        // The separator is only added after the last static definition when free text follows it.
        var freeTextFollows = AtisStation.AirportConditionsBeforeFreeText &&
                              (!string.IsNullOrWhiteSpace(_previousFreeTextAirportConditions) || !string.IsNullOrWhiteSpace(SelectedAtisPreset.AirportConditions));
        var staticDefinitionsString = StaticDefinitionJoiner.Join(
            staticDefinitions, AtisStation.AirportConditionsSeparator, trimTrailingPeriod: true, terminate: !freeTextFollows);

        // Insert static definitions before free-text
        if (AtisStation.AirportConditionsBeforeFreeText)
        {
            if (staticDefinitions.Count > 0)
            {
                if (freeTextFollows)
                {
                    staticDefinitionsString += StaticDefinitionJoiner.Normalize(AtisStation.AirportConditionsSeparator);
                }

                // Insert static definitions
                AirportConditionsTextDocument.Insert(0, staticDefinitionsString);

                // Mark static definitions segment as readonly
                ReadOnlyAirportConditions.Add(new TextSegment
                {
                    StartOffset = 0, Length = staticDefinitionsString.Length
                });

                _airportConditionsFreeTextOffset = staticDefinitionsString.Length;
            }

            // Insert free-text after static definitions
            if (!string.IsNullOrEmpty(_previousFreeTextAirportConditions))
            {
                AirportConditionsTextDocument.Insert(_airportConditionsFreeTextOffset,
                    _previousFreeTextAirportConditions.Trim());
            }
            else if (!string.IsNullOrEmpty(SelectedAtisPreset.AirportConditions))
            {
                AirportConditionsTextDocument.Insert(_airportConditionsFreeTextOffset,
                    SelectedAtisPreset.AirportConditions);
            }
        }
        else
        {
            var textToInsert = !string.IsNullOrEmpty(_previousFreeTextAirportConditions)
                ? _previousFreeTextAirportConditions.Trim()
                : SelectedAtisPreset?.AirportConditions?.Trim();

            if (!string.IsNullOrEmpty(textToInsert))
            {
                var hasStaticDefinitions = staticDefinitions.Count > 0;
                AirportConditionsTextDocument.Insert(0, hasStaticDefinitions ? textToInsert + " " : textToInsert);
                _airportConditionsFreeTextOffset = textToInsert.Length + (hasStaticDefinitions ? 1 : 0);
            }

            // Insert static definitions after free-text
            if (staticDefinitions.Count > 0)
            {
                AirportConditionsTextDocument.Insert(_airportConditionsFreeTextOffset, staticDefinitionsString);

                // Mark static definitions segment as readonly
                ReadOnlyAirportConditions.Add(new TextSegment
                {
                    StartOffset = _airportConditionsFreeTextOffset, Length = staticDefinitionsString.Length
                });
            }
        }
    }

    private async void HandleIsNewAtisChanged(bool isNewAtis)
    {
        try
        {
            await PublishAtisToWebsocket();
        }
        catch (Exception e)
        {
            Log.Error(e, "Error in HandleIsNewAtisChanged");
        }
    }

    private async Task HandleAtisLetterChanged()
    {
        if (!AtisStation.AtisVoice.IsAutomatic ||
            NetworkConnectionStatus != NetworkConnectionStatus.Connected ||
            SelectedAtisPreset == null ||
            _networkConnection == null ||
            _voiceServerConnection == null ||
            _decodedMetar == null)
        {
            return;
        }

        await _atisLetterChangedCts.CancelAsync();
        _atisLetterChangedCts = new CancellationTokenSource();
        var localToken = _atisLetterChangedCts.Token;

        try
        {
            await BuildAtis(localToken);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "HandleAtisLetterChanged Exception");
            NotificationManager?.Show(new Notification("Error", ex.Message), NotificationType.Error);
            Dispatcher.UIThread.Post(() =>
            {
                Wind = null;
                Altimeter = null;
                Metar = null;
                ObservationTime = null;
            });
        }
    }

    private async Task BuildAtis(CancellationToken cancelToken, bool notifySubscribers = true)
    {
        if (SelectedAtisPreset == null || _decodedMetar == null)
            return;

        if (NetworkConnectionStatus != NetworkConnectionStatus.Connected)
            return;

        // Cancel any existing debounce task to reset the timer for RequestVoiceAtis
        _debounceCts.Cancel();
        _debounceCts.Dispose();
        _debounceCts = new CancellationTokenSource();

        try
        {
            // Only allow one request at a time
            await _buildAtisLock.WaitAsync(cancelToken);

            try
            {
                // Builds the textual ATIS
                var textAtis = await _atisBuilder.BuildTextAtis(AtisStation, SelectedAtisPreset, AtisLetter,
                    _decodedMetar, cancelToken);

                // Sets the textual ATIS
                TextAtis = textAtis?.ToUpperInvariant();

                // Sets the ATIS letter
                AtisStation.AtisLetter = AtisLetter;

                // Publishes the ATIS to the hub server, unless an identical ATIS was just published
                var hubKey = $"{AtisLetter}|{Metar}|{Wind}|{Altimeter}|{AtisStation.TextAtis}";
                if (hubKey != _lastBuiltAtisHubKey)
                {
                    _lastBuiltAtisHubKey = hubKey;
                    await PublishAtisToHub();
                }

                // Publishes the ATIS to connected websocket clients
                await PublishAtisToWebsocket();

                if (notifySubscribers)
                {
                    // Notifies subscribed VATSIM clients
                    _networkConnection?.SendSubscriberNotification(AtisLetter);
                }

                // Posts an update to the configured IDS endpoint URL
                await _atisBuilder.UpdateIds(AtisStation, SelectedAtisPreset, AtisLetter, cancelToken);

                // Create a debounced task to request the voice ATIS after a 5-second delay
                // The task is canceled and restarted if BuildAtis is called again within the delay
                _ = Task.Run(async () =>
                {
                    try
                    {
                        // Wait for the debounce period unless canceled
                        await Task.Delay(_debounceDelay, _debounceCts.Token);

                        // Request the voice ATIS after the delay
                        await RequestVoiceAtis(cancelToken);
                    }
                    catch (TaskCanceledException)
                    {
                        // Ignore cancellation
                    }
                    catch (OperationCanceledException)
                    {
                        // Ignore cancellation
                    }
                }, cancelToken);
            }
            catch (OperationCanceledException)
            {
                // Ignore
            }
            finally
            {
                _buildAtisLock.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Ignore
        }
    }

    private void OnGetAtisReceived(object? sender, GetAtisReceived e)
    {
        // Throw exception to the websocket client if both ID and Station are provided.
        if (!string.IsNullOrEmpty(e.StationId) && !string.IsNullOrEmpty(e.Station))
        {
            throw new Exception("Cannot provide both Id and Station.");
        }

        // If a specific station ID is provided, it must match the current station's ID.
        if (!string.IsNullOrEmpty(e.StationId) && e.StationId != AtisStation.Id)
        {
            return;
        }

        // If a station identifier is provided, both the identifier and the ATIS type must match.
        if (!string.IsNullOrEmpty(e.Station) &&
            (e.Station != AtisStation.Identifier || e.AtisType != AtisStation.AtisType))
        {
            return;
        }

        // If no specific station ID or identifier is provided, the request is treated as a request for all stations.
        PublishAtisToWebsocket(e.Session).SafeFireAndForget();
    }

    private void OnAcknowledgeAtisUpdateReceived(object? sender, AcknowledgeAtisUpdateReceived e)
    {
        // Throw exception to the websocket client if both ID and Station are provided.
        if (!string.IsNullOrEmpty(e.StationId) && !string.IsNullOrEmpty(e.Station))
        {
            throw new Exception("Cannot provide both Id and Station.");
        }

        // If a specific station ID is provided, it must match the current station's ID.
        if (!string.IsNullOrEmpty(e.StationId) && e.StationId != AtisStation.Id)
        {
            return;
        }

        // If a station identifier is provided, both the identifier and the ATIS type must match.
        if (!string.IsNullOrEmpty(e.Station) &&
            (e.Station != AtisStation.Identifier || e.AtisType != AtisStation.AtisType))
        {
            return;
        }

        // If no specific station ID or identifier is provided, the request is treated as a request for all stations.
        HandleAcknowledgeAtisUpdate();
    }

    private void OnConfigureAtisReceived(object? sender, GetConfigureAtisReceived e)
    {
        if (e.Payload == null)
            return;

        if (!string.IsNullOrEmpty(e.Payload.Id) && !string.IsNullOrEmpty(e.Payload.Station))
            throw new Exception("Cannot provide both Id and Station.");

        var isMatchingId = !string.IsNullOrEmpty(e.Payload.Id) && AtisStation.Id == e.Payload.Id;
        var isMatchingStation = !string.IsNullOrEmpty(e.Payload.Station) &&
                                AtisStation.Identifier == e.Payload.Station &&
                                AtisStation.AtisType == e.Payload.AtisType;

        if (isMatchingId || isMatchingStation)
        {
            // Omitted fields are left untouched so a limited payload doesn't wipe existing data.
            AtisPreset? preset = null;
            if (!string.IsNullOrEmpty(e.Payload.Preset))
            {
                preset = AtisStation.Presets.FirstOrDefault(x => x.Name == e.Payload.Preset);
                if (preset == null)
                    throw new Exception($"Invalid Preset: {e.Payload.Preset}");
            }

            Dispatcher.UIThread.Invoke(() =>
            {
                if (e.Payload.SyncAtisLetter.HasValue)
                {
                    _websocketSyncAtisLetter = e.Payload.SyncAtisLetter.Value;
                    SyncAtisLetter().SafeFireAndForget(onException: ex => Log.Error(ex, "Failed to sync ATIS letter"));
                }

                if (preset != null)
                    SelectedAtisPreset = preset;

                UpdatePresetData(e.Payload);
            });
        }
    }

    private void UpdatePresetData(ConfigureAtisMessage.ConfigureAtisMessagePayload payload)
    {
        if (SelectedAtisPreset != null)
            payload.ApplyTo(SelectedAtisPreset);

        if (payload.AirportConditionsFreeText != null && AirportConditionsTextDocument != null)
            AirportConditionsTextDocument.Text = payload.AirportConditionsFreeText;

        if (payload.NotamsFreeText != null && NotamsTextDocument != null)
            NotamsTextDocument.Text = payload.NotamsFreeText;
    }

    private void OnConnectAtisReceived(object? sender, GetConnectAtisReceived e)
    {
        if (e.Payload == null)
            return;

        if (!string.IsNullOrEmpty(e.Payload.Id) && !string.IsNullOrEmpty(e.Payload.Station))
            throw new Exception("Cannot provide both Id and Station.");

        if (SelectedAtisPreset == null || NetworkConnectionStatus == NetworkConnectionStatus.Connected)
            return;

        var isMatchingId = !string.IsNullOrEmpty(e.Payload.Id) && AtisStation.Id == e.Payload.Id;
        var isMatchingStation = !string.IsNullOrEmpty(e.Payload.Station) &&
                                AtisStation.Identifier == e.Payload.Station &&
                                AtisStation.AtisType == e.Payload.AtisType;

        if (isMatchingId || isMatchingStation)
        {
            Dispatcher.UIThread.Invoke(() => { NetworkConnectCommand.Execute().Subscribe(); });
        }
    }

    private void OnDisconnectAtisReceived(object? sender, GetDisconnectAtisReceived e)
    {
        if (e.Payload == null)
            return;

        if (!string.IsNullOrEmpty(e.Payload.Id) && !string.IsNullOrEmpty(e.Payload.Station))
            throw new Exception("Cannot provide both Id and Station.");

        if (NetworkConnectionStatus != NetworkConnectionStatus.Connected)
            return;

        var isMatchingId = !string.IsNullOrEmpty(e.Payload.Id) && AtisStation.Id == e.Payload.Id;
        var isMatchingStation = !string.IsNullOrEmpty(e.Payload.Station) &&
                                AtisStation.Identifier == e.Payload.Station &&
                                AtisStation.AtisType == e.Payload.AtisType;

        if (isMatchingId || isMatchingStation)
        {
            Dispatcher.UIThread.Invoke(async () => { await Disconnect(); });
        }
    }

    private void OnSetAtisLetterReceived(object? sender, GetSetAtisLetterReceived e)
    {
        if (e.Payload == null)
            return;

        var isMatchingId = !string.IsNullOrEmpty(e.Payload.Id) && AtisStation.Id == e.Payload.Id;
        var isMatchingStation = !string.IsNullOrEmpty(e.Payload.Station) &&
                                AtisStation.Identifier == e.Payload.Station &&
                                AtisStation.AtisType == e.Payload.AtisType;

        if (!isMatchingId && !isMatchingStation)
            return;

        // An observed ATIS belongs to another controller, and its letter follows theirs.
        if (NetworkConnectionStatus == NetworkConnectionStatus.Observer)
            throw new Exception("Cannot change the letter of an ATIS another controller is publishing.");

        // Worked out before reaching the UI thread, so a letter outside the code range throws back to the
        // websocket client.
        var letter = e.Payload.Resolve(AtisLetter, AtisStation.CodeRange);
        Dispatcher.UIThread.Invoke(() => { AtisLetter = letter; });
    }

    private void HandleAcknowledgeAtisUpdate(PointerPressedEventArgs? args = null)
    {
        if (IsNewAtis)
        {
            if (args != null)
            {
                var point = args.GetCurrentPoint(null);
                if (point.Properties.IsRightButtonPressed || point.Properties.IsMiddleButtonPressed)
                {
                    EventBus.Instance.Publish(new AcknowledgeAllAtisUpdates());
                }
            }

            IsNewAtis = false;
        }
    }

    private async Task<bool> SyncAtisLetter()
    {
        if (string.IsNullOrEmpty(Identifier))
            return false;

        try
        {
            var requestDto = new DigitalAtisRequestDto { Id = Identifier, AtisType = AtisType };
            var atisLetter = await _atisHubConnection.GetDigitalAtisLetter(requestDto);
            if (atisLetter is { } letter &&
                letter >= AtisStation.CodeRange.Low && letter <= AtisStation.CodeRange.High)
            {
                await SetAtisLetterCommand.Execute(letter);
                return true;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to sync ATIS letter");
        }

        return false;
    }

    private void AcknowledgeOrIncrementAtisLetter()
    {
        if (IsNewAtis)
        {
            IsNewAtis = false;
            return;
        }

        if (AtisLetter >= AtisStation.CodeRange.High)
            AtisLetter = AtisStation.CodeRange.Low;
        else
            AtisLetter++;
    }

    private void DecrementAtisLetter()
    {
        if (AtisLetter <= AtisStation.CodeRange.Low)
            AtisLetter = AtisStation.CodeRange.High;
        else
            AtisLetter--;
    }

    /// <summary>
    /// A recording of a voice ATIS section and the spoken text it was recorded for.
    /// </summary>
    /// <param name="Pcm">The recorded audio.</param>
    /// <param name="SpokenText">The spoken text at the time of recording.</param>
    private sealed record RecordedSection(byte[] Pcm, string SpokenText);
}
