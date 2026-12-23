// <copyright file="SandboxViewModel.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using DynamicData;
using DynamicData.Binding;
using ReactiveUI;
using Serilog;
using Vatsim.Vatis.Atis;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Events;
using Vatsim.Vatis.Events.EventBus;
using Vatsim.Vatis.Networking.Vatsim;
using Vatsim.Vatis.Profiles;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Sessions;
using Vatsim.Vatis.Ui.Common;
using Vatsim.Vatis.Ui.Dialogs.MessageBox;
using Vatsim.Vatis.Ui.Models;
using Vatsim.Vatis.Voice.Audio;
using Vatsim.Vatis.Weather;
using Vatsim.Vatis.Weather.Decoder;
using Vatsim.Vatis.Weather.Decoder.Entity;

namespace Vatsim.Vatis.Ui.ViewModels.AtisConfiguration;

/// <summary>
/// Represents the view model for the sandbox environment.
/// </summary>
public class SandboxViewModel : ReactiveViewModelBase, IDisposable, ISpokenTextSource
{
    private readonly IProfileRepository _profileRepository;
    private readonly ISessionManager _sessionManager;
    private readonly IWindowFactory _windowFactory;
    private readonly IAtisBuilder _atisBuilder;
    private readonly IVatsimDataService _vatsimDataService;
    private readonly IMetarRepository _metarRepository;
    private readonly IDatisRepository _datisRepository;
    private readonly Random _random = new();
    private readonly MetarDecoder _metarDecoder = new();
    private readonly CompositeDisposable _disposables = [];
    private CancellationTokenSource _cancellationToken;
    private ObservableCollection<AtisPreset>? _presets;
    private AtisPreset? _selectedPreset;
    private AtisStation? _selectedStation;
    private AtisPreset? _previousPreset;
    private bool _revertingPreset;
    private int _notamFreeTextOffset;
    private int _airportConditionsFreeTextOffset;
    private string? _sandboxMetar;
    private bool _hasUnsavedAirportConditions;
    private bool _hasUnsavedNotams;
    private bool _isLoading;
    private int _refreshVersion;
    private TextDocument? _airportConditionsTextDocument = new();
    private TextDocument? _notamsTextDocument = new();
    private TextDocument _textAtisTextDocument = new();
    private TextDocument _voiceAtisTextDocument = new();
    private List<ICompletionData> _contractionCompletionData = [];
    private bool _isSandboxPlaybackActive;
    private AtisBuilderVoiceAtisResponse? _atisBuilderVoiceResponse;
    private RecordedSection? _recordedAirportConditions;
    private RecordedSection? _recordedNotams;
    private string? _previousFreeTextNotams;
    private string? _previousFreeTextAirportConditions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SandboxViewModel"/> class.
    /// </summary>
    /// <param name="windowFactory">An instance of <see cref="IWindowFactory"/> used for creating application windows.</param>
    /// <param name="atisBuilder">An instance of <see cref="IAtisBuilder"/> used for building ATIS.</param>
    /// <param name="metarRepository">An instance of <see cref="IMetarRepository"/> used for accessing METAR data.</param>
    /// <param name="profileRepository">An instance of <see cref="IProfileRepository"/> used for managing user profiles.</param>
    /// <param name="sessionManager">An instance of <see cref="ISessionManager"/> used for managing sessions.</param>
    /// <param name="datisRepository">An instance of <see cref="IDatisRepository"/> used for fetching D-ATIS data.</param>
    /// <param name="vatsimDataService">An instance of <see cref="IVatsimDataService"/> used for online-station conditions.</param>
    public SandboxViewModel(IWindowFactory windowFactory, IAtisBuilder atisBuilder, IMetarRepository metarRepository,
        IProfileRepository profileRepository, ISessionManager sessionManager, IDatisRepository datisRepository,
        IVatsimDataService vatsimDataService)
    {
        _datisRepository = datisRepository;
        _vatsimDataService = vatsimDataService;
        _windowFactory = windowFactory;
        _atisBuilder = atisBuilder;
        _metarRepository = metarRepository;
        _profileRepository = profileRepository;
        _sessionManager = sessionManager;
        _cancellationToken = new CancellationTokenSource();

        AtisStationChanged = ReactiveCommand.Create<AtisStation>(HandleAtisStationChanged);
        FetchSandboxMetarCommand = ReactiveCommand.CreateFromTask(HandleFetchSandboxMetar);
        SelectedPresetChangedCommand = ReactiveCommand.CreateFromTask<AtisPreset>(HandleSelectedPresetChanged);
        OpenStaticAirportConditionsDialogCommand =
            ReactiveCommand.CreateFromTask(HandleOpenStaticAirportConditionsDialog);
        OpenStaticNotamsDialogCommand = ReactiveCommand.CreateFromTask(HandleOpenStaticNotamsDialog);
        SaveAirportConditionsTextCommand = ReactiveCommand.Create(HandleSaveAirportConditionsText);
        SaveNotamsTextCommand = ReactiveCommand.Create(HandleSaveNotamsText);
        RecordAirportConditionsCommand = ReactiveCommand.CreateFromTask(() => HandleRecordSection(notams: false));
        RecordNotamsCommand = ReactiveCommand.CreateFromTask(() => HandleRecordSection(notams: true));
        ClearRecordedAirportConditionsCommand = ReactiveCommand.CreateFromTask(() => HandleClearRecordedSection(false));
        ClearRecordedNotamsCommand = ReactiveCommand.CreateFromTask(() => HandleClearRecordedSection(true));

        var canRefreshAtis = this.WhenAnyValue(
            x => x.IsSandboxPlaybackActive,
            x => x.SandboxMetar,
            x => x.SelectedPreset,
            (playback, metar, preset) => playback == false && !string.IsNullOrEmpty(metar) && preset != null);
        RefreshSandboxAtisCommand = ReactiveCommand.CreateFromTask(HandleRefreshSandboxAtis, canRefreshAtis);

        var canPlaySandboxAtis = this.WhenAnyValue(
            x => x.AtisBuilderVoiceResponse,
            (resp) => resp?.AudioBytes != null);
        PlaySandboxAtisCommand = ReactiveCommand.CreateFromTask(HandlePlaySandboxAtis, canPlaySandboxAtis);

        ReadOnlyAirportConditions = new TextSegmentCollection<TextSegment>(AirportConditionsTextDocument);
        ReadOnlyNotams = new TextSegmentCollection<TextSegment>(NotamsTextDocument);

        _disposables.Add(EventBus.Instance.Subscribe<StationPresetsChanged>(evt =>
        {
            if (evt.Id == SelectedStation?.Id)
            {
                Presets = [.. SelectedStation.Presets];
            }
        }));
        _disposables.Add(EventBus.Instance.Subscribe<ContractionsUpdated>(evt =>
        {
            if (evt.StationId == SelectedStation?.Id)
            {
                LoadContractionData();
            }
        }));
    }

    /// <summary>
    /// Occurs when a preset switch is cancelled and the preset dropdown needs to go back to the selected preset.
    /// </summary>
    public event Action? PresetSelectionReverted;

    /// <summary>
    /// Gets or sets the dialog owner used for displaying dialogs within the view model.
    /// </summary>
    public IDialogOwner? DialogOwner { get; set; }

    /// <summary>
    /// Gets the command executed when the ATIS station changes.
    /// </summary>
    public ReactiveCommand<AtisStation, Unit> AtisStationChanged { get; }

    /// <summary>
    /// Gets the command used to fetch the sandbox METAR.
    /// </summary>
    public ReactiveCommand<Unit, Unit> FetchSandboxMetarCommand { get; }

    /// <summary>
    /// Gets the command executed when the selected preset changes.
    /// </summary>
    public ReactiveCommand<AtisPreset, Unit> SelectedPresetChangedCommand { get; }

    /// <summary>
    /// Gets the command used to open the static airport conditions dialog.
    /// </summary>
    public ReactiveCommand<Unit, Unit> OpenStaticAirportConditionsDialogCommand { get; }

    /// <summary>
    /// Gets the command used to open the static NOTAMs dialog.
    /// </summary>
    public ReactiveCommand<Unit, Unit> OpenStaticNotamsDialogCommand { get; }

    /// <summary>
    /// Gets the command used to save the airport conditions text.
    /// </summary>
    public ReactiveCommand<Unit, Unit> SaveAirportConditionsTextCommand { get; }

    /// <summary>
    /// Gets the command used to save the NOTAMs text.
    /// </summary>
    public ReactiveCommand<Unit, Unit> SaveNotamsTextCommand { get; }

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
    /// Gets a value indicating whether a recording is replacing the spoken airport conditions.
    /// </summary>
    public bool HasRecordedAirportConditions => _recordedAirportConditions != null;

    /// <summary>
    /// Gets a value indicating whether a recording is replacing the spoken NOTAMs.
    /// </summary>
    public bool HasRecordedNotams => _recordedNotams != null;

    /// <summary>
    /// Gets the command used to refresh the sandbox ATIS.
    /// </summary>
    public ReactiveCommand<Unit, Unit> RefreshSandboxAtisCommand { get; }

    /// <summary>
    /// Gets the command used to play the sandbox ATIS.
    /// </summary>
    public ReactiveCommand<Unit, Unit> PlaySandboxAtisCommand { get; }

    /// <summary>
    /// Gets or sets the collection of ATIS presets.
    /// </summary>
    public ObservableCollection<AtisPreset>? Presets
    {
        get => _presets;
        set => this.RaiseAndSetIfChanged(ref _presets, value);
    }

    /// <summary>
    /// Gets or sets the selected ATIS preset.
    /// </summary>
    public AtisPreset? SelectedPreset
    {
        get
        {
            return _selectedPreset;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _selectedPreset, value);
            this.RaisePropertyChanged(nameof(IsExternalPreset));
        }
    }

    /// <summary>
    /// Gets a value indicating whether the sandbox ATIS is currently being generated.
    /// </summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => this.RaiseAndSetIfChanged(ref _isLoading, value);
    }

    /// <summary>
    /// Gets a value indicating whether the selected preset generates its ATIS with an external generator.
    /// </summary>
    public bool IsExternalPreset => SelectedPreset is { ExternalGenerator.Enabled: true };

    /// <summary>
    /// Gets or sets the selected ATIS station.
    /// </summary>
    public AtisStation? SelectedStation
    {
        get => _selectedStation;
        set => this.RaiseAndSetIfChanged(ref _selectedStation, value);
    }

    /// <summary>
    /// Gets or sets the sandbox METAR.
    /// </summary>
    public string? SandboxMetar
    {
        get => _sandboxMetar;
        set => this.RaiseAndSetIfChanged(ref _sandboxMetar, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether there are unsaved airport conditions.
    /// </summary>
    public bool HasUnsavedAirportConditions
    {
        get => _hasUnsavedAirportConditions;
        set => this.RaiseAndSetIfChanged(ref _hasUnsavedAirportConditions, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether there are unsaved NOTAMs.
    /// </summary>
    public bool HasUnsavedNotams
    {
        get => _hasUnsavedNotams;
        set => this.RaiseAndSetIfChanged(ref _hasUnsavedNotams, value);
    }

    /// <summary>
    /// Gets the free text representation of the airport conditions.
    /// </summary>
    public string? AirportConditionsFreeText => AirportConditionsTextDocument?.Text;

    /// <summary>
    /// Gets or sets the airport conditions text document.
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
    /// Gets or sets the NOTAMs text document.
    /// </summary>
    public TextDocument? NotamsTextDocument
    {
        get => _notamsTextDocument;
        set => this.RaiseAndSetIfChanged(ref _notamsTextDocument, value);
    }

    /// <summary>
    /// Gets or sets the text ATIS text document.
    /// </summary>
    public TextDocument TextAtisTextDocument
    {
        get => _textAtisTextDocument;
        set => this.RaiseAndSetIfChanged(ref _textAtisTextDocument, value);
    }

    /// <summary>
    /// Gets or sets the text ATIS text document.
    /// </summary>
    public TextDocument VoiceAtisTextDocument
    {
        get => _voiceAtisTextDocument;
        set => this.RaiseAndSetIfChanged(ref _voiceAtisTextDocument, value);
    }

    /// <summary>
    /// Gets or sets the collection of read-only airport condition text segments.
    /// </summary>
    public TextSegmentCollection<TextSegment> ReadOnlyAirportConditions { get; set; }

    /// <summary>
    /// Gets or sets the collection of read-only NOTAM text segments.
    /// </summary>
    public TextSegmentCollection<TextSegment> ReadOnlyNotams { get; set; }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> BuiltInContractions => _atisBuilder.BuiltInContractions;

    /// <summary>
    /// Gets or sets the contraction completion data.
    /// </summary>
    public List<ICompletionData> ContractionCompletionData
    {
        get => _contractionCompletionData;
        set => this.RaiseAndSetIfChanged(ref _contractionCompletionData, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether sandbox playback is active.
    /// </summary>
    public bool IsSandboxPlaybackActive
    {
        get => _isSandboxPlaybackActive;
        set => this.RaiseAndSetIfChanged(ref _isSandboxPlaybackActive, value);
    }

    /// <summary>
    /// Gets or sets the ATIS builder response.
    /// </summary>
    public AtisBuilderVoiceAtisResponse? AtisBuilderVoiceResponse
    {
        get => _atisBuilderVoiceResponse;
        set => this.RaiseAndSetIfChanged(ref _atisBuilderVoiceResponse, value);
    }

    /// <summary>
    /// Selects the given preset, as if it had been picked from the preset list, and refreshes the sandbox ATIS.
    /// The sandbox METAR is fetched first if it is empty.
    /// </summary>
    /// <param name="preset">The preset to select.</param>
    /// <returns>A task that completes when the sandbox ATIS has been refreshed.</returns>
    public async Task SelectPresetAndRefresh(AtisPreset preset)
    {
        if (Presets == null || !Presets.Contains(preset))
            return;

        await SelectedPresetChangedCommand.Execute(preset);

        if (SelectedPreset != preset)
            return;

        if (string.IsNullOrEmpty(SandboxMetar))
        {
            await FetchSandboxMetarCommand.Execute();
        }

        if (!string.IsNullOrEmpty(SandboxMetar))
        {
            await RefreshSandboxAtisCommand.Execute();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        IsSandboxPlaybackActive = false;
        NativeAudio.StopBufferPlayback();
        _disposables.Dispose();

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Applies sandbox configuration by verifying the state of unsaved data and stopping sandbox playback if required.
    /// </summary>
    /// <returns>
    /// Returns <c>true</c> if the configuration is applied successfully; <c>false</c> if there are unsaved airport conditions or NOTAMs.
    /// </returns>
    public bool ApplyConfig()
    {
        if (HasUnsavedNotams || HasUnsavedAirportConditions)
            return false;

        IsSandboxPlaybackActive = false;
        NativeAudio.StopBufferPlayback();

        return true;
    }

    /// <inheritdoc/>
    public string? GetSpokenText(string token)
    {
        if (SelectedStation == null)
            return null;

        try
        {
            return _atisBuilder.GetSpokenText(token, SelectedStation);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the text the user typed in an editor, without the read-only part that comes from the static definitions.
    /// </summary>
    private static string? GetFreeText(TextDocument? document, TextSegmentCollection<TextSegment> readOnlySegments)
    {
        string? freeText;

        var readonlySegment = readOnlySegments.FirstSegment;
        if (readonlySegment != null)
        {
            freeText = readonlySegment.StartOffset > 0
                ? document?.Text[..readonlySegment.StartOffset]
                : document?.Text[readonlySegment.Length..];
        }
        else
        {
            freeText = document?.Text;
        }

        return freeText?.Trim();
    }

    private void HandleAtisStationChanged(AtisStation? station)
    {
        if (station == null)
            return;

        SelectedPreset = null;
        SelectedStation = station;
        Presets = [.. station.Presets];
        SandboxMetar = "";
        HasUnsavedAirportConditions = false;
        HasUnsavedNotams = false;
        SetRecordedSection(notams: false, null);
        SetRecordedSection(notams: true, null);
        TextAtisTextDocument.Text = "";
        VoiceAtisTextDocument.Text = "";

        if (AirportConditionsTextDocument != null)
        {
            AirportConditionsTextDocument.Text = "";
        }

        if (NotamsTextDocument != null)
        {
            NotamsTextDocument.Text = "";
        }

        IsSandboxPlaybackActive = false;
        NativeAudio.StopBufferPlayback();
        LoadContractionData();
    }

    private async Task HandlePlaySandboxAtis(CancellationToken token)
    {
        if (SelectedStation == null || SelectedPreset == null || AtisBuilderVoiceResponse == null)
            return;

        await _cancellationToken.CancelAsync();
        _cancellationToken.Dispose();
        _cancellationToken = new CancellationTokenSource();

        if (AtisBuilderVoiceResponse.AudioBytes == null)
            return;

        if (!IsSandboxPlaybackActive)
        {
            IsSandboxPlaybackActive = NativeAudio.StartBufferPlayback(AtisBuilderVoiceResponse.AudioBytes,
                AtisBuilderVoiceResponse.AudioBytes.Length);
        }
        else
        {
            IsSandboxPlaybackActive = false;
            NativeAudio.StopBufferPlayback();
        }
    }

    private async Task HandleRefreshSandboxAtis()
    {
        var version = Interlocked.Increment(ref _refreshVersion);
        try
        {
            if (SelectedStation == null || SelectedPreset == null)
                return;

            NativeAudio.StopBufferPlayback();
            AtisBuilderVoiceResponse = null;

            await _cancellationToken.CancelAsync();
            _cancellationToken.Dispose();
            _cancellationToken = new CancellationTokenSource();

            TextAtisTextDocument.Text = "";
            VoiceAtisTextDocument.Text = "";
            IsLoading = true;

            var randomLetter =
                (char)_random.Next(SelectedStation.CodeRange.Low, SelectedStation.CodeRange.High + 1);

            if (SandboxMetar != null)
            {
                var decodedMetar = _metarDecoder.ParseNotStrict(SandboxMetar);
                if (IsExternalPreset)
                {
                    await RefreshExternalAtis(randomLetter, decodedMetar);
                    return;
                }

                var (preset, letter) = await GetPreviewPreset(SelectedStation, SelectedPreset, randomLetter);
                randomLetter = letter;

                var textAtis = await _atisBuilder.BuildTextAtis(SelectedStation, preset, randomLetter,
                    decodedMetar, _cancellationToken.Token);
                var recordings = await GetCurrentSectionRecordings(preset, randomLetter, decodedMetar,
                    _cancellationToken.Token);
                AtisBuilderVoiceResponse = await _atisBuilder.BuildVoiceAtis(SelectedStation, preset,
                    randomLetter, decodedMetar, _cancellationToken.Token, true, recordings);
                TextAtisTextDocument.Text = textAtis?.ToUpperInvariant() ?? "";
                VoiceAtisTextDocument.Text = AtisBuilderVoiceResponse.SpokenText?.ToUpperInvariant() ?? "";
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to refresh sandbox ATIS for station {StationId} {Identifier} with preset {PresetId}",
                SelectedStation?.Id, SelectedStation?.Identifier, SelectedPreset?.Id);
            TextAtisTextDocument.Text = "Error: " + ex.Message;
            VoiceAtisTextDocument.Text = "";
        }
        finally
        {
            // Only the most recent refresh clears the indicator, so a superseded refresh can't hide it early.
            if (version == _refreshVersion)
            {
                IsLoading = false;
            }
        }
    }

    private async Task RefreshExternalAtis(char letter, DecodedMetar metar)
    {
        if (SelectedStation == null || SelectedPreset?.ExternalGenerator == null)
            return;

        var generator = SelectedPreset.ExternalGenerator;
        TextAtisTextDocument.Text = "";
        VoiceAtisTextDocument.Text = "";

        if (!string.IsNullOrEmpty(generator.TextUrl))
        {
            try
            {
                var text = await _atisBuilder.GetExternalTextAtis(SelectedStation, SelectedPreset, letter.ToString(),
                    metar.RawMetar);
                TextAtisTextDocument.Text = text?.ToUpperInvariant() ?? "Error: Failed to fetch text ATIS.";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Error(ex, "Failed to fetch external text ATIS for sandbox");
                TextAtisTextDocument.Text = "Error: Failed to fetch text ATIS. See log for details.";
            }
        }

        if (!string.IsNullOrEmpty(generator.VoiceUrl))
        {
            try
            {
                AtisBuilderVoiceResponse = await _atisBuilder.GetExternalVoiceAtis(SelectedStation, SelectedPreset,
                    letter.ToString(), metar.RawMetar, _cancellationToken.Token);
                VoiceAtisTextDocument.Text = AtisBuilderVoiceResponse?.SpokenText?.ToUpperInvariant() ??
                                             "Error: Failed to fetch voice ATIS.";
            }
            catch (AtisBuilderException ex)
            {
                Log.Error(ex, "Failed to build external voice ATIS for sandbox");
                VoiceAtisTextDocument.Text = "Error: " + ex.Message;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Error(ex, "Failed to fetch external voice ATIS for sandbox");
                VoiceAtisTextDocument.Text = "Error: Failed to fetch voice ATIS. See log for details.";
            }
        }
    }

    private void HandleSaveNotamsText()
    {
        if (SelectedPreset == null)
            return;

        SelectedPreset.Notams = GetFreeText(NotamsTextDocument, ReadOnlyNotams);

        if (_sessionManager.CurrentProfile != null)
            _profileRepository.Save(_sessionManager.CurrentProfile);

        HasUnsavedNotams = false;
    }

    private async Task HandleOpenStaticNotamsDialog()
    {
        if (DialogOwner == null || SelectedStation == null)
            return;

        var dlg = _windowFactory.CreateStaticNotamsDialog();
        dlg.Topmost = ((Window)DialogOwner).Topmost;
        if (dlg.DataContext is StaticNotamsDialogViewModel viewModel)
        {
            viewModel.Definitions = new ObservableCollection<StaticDefinition>(SelectedStation.NotamDefinitions);
            viewModel.ContractionCompletionData = ContractionCompletionData;
            viewModel.Runways = ActiveRunways.FromPresets(SelectedStation?.Presets ?? []);
            viewModel.SpokenTextSource = this;
            viewModel.IncludeBeforeFreeText = SelectedStation.NotamsBeforeFreeText;
            viewModel.Separator = SelectedStation.NotamsSeparator;

            viewModel.WhenAnyValue(x => x.Separator).Skip(1).Subscribe(val =>
            {
                SelectedStation.NotamsSeparator = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.WhenAnyValue(x => x.IncludeBeforeFreeText).Subscribe(val =>
            {
                SelectedStation.NotamsBeforeFreeText = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.Definitions.ToObservableChangeSet().AutoRefresh(x => x.Enabled).Bind(out var changes).Subscribe(
                _ =>
                {
                    SelectedStation.NotamDefinitions.Clear();
                    SelectedStation.NotamDefinitions.AddRange(changes);
                    if (_sessionManager.CurrentProfile != null)
                        _profileRepository.Save(_sessionManager.CurrentProfile);
                });

            viewModel.Definitions.CollectionChanged += (_, _) =>
            {
                var idx = 0;
                SelectedStation.NotamDefinitions.Clear();
                foreach (var item in viewModel.Definitions)
                {
                    item.Ordinal = ++idx;
                    SelectedStation.NotamDefinitions.Add(item);
                }

                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            };
        }

        await dlg.ShowDialog((Window)DialogOwner);

        MonitorOnlineControllersIfNeeded();

        // Update the free-form text area after the dialog is closed
        PopulateNotams();
    }

    private void HandleSaveAirportConditionsText()
    {
        if (SelectedPreset == null)
            return;

        SelectedPreset.AirportConditions = GetFreeText(AirportConditionsTextDocument, ReadOnlyAirportConditions);

        if (_sessionManager.CurrentProfile != null)
            _profileRepository.Save(_sessionManager.CurrentProfile);

        HasUnsavedAirportConditions = false;
    }

    private async Task HandleOpenStaticAirportConditionsDialog()
    {
        if (DialogOwner == null || SelectedStation == null)
            return;

        var dlg = _windowFactory.CreateStaticAirportConditionsDialog();
        dlg.Topmost = ((Window)DialogOwner).Topmost;
        if (dlg.DataContext is StaticAirportConditionsDialogViewModel viewModel)
        {
            viewModel.Definitions =
                new ObservableCollection<StaticDefinition>(SelectedStation.AirportConditionDefinitions);
            viewModel.ContractionCompletionData = ContractionCompletionData;
            viewModel.Runways = ActiveRunways.FromPresets(SelectedStation?.Presets ?? []);
            viewModel.SpokenTextSource = this;
            viewModel.IncludeBeforeFreeText = SelectedStation.AirportConditionsBeforeFreeText;
            viewModel.Separator = SelectedStation.AirportConditionsSeparator;

            viewModel.WhenAnyValue(x => x.Separator).Skip(1).Subscribe(val =>
            {
                SelectedStation.AirportConditionsSeparator = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.WhenAnyValue(x => x.IncludeBeforeFreeText).Subscribe(val =>
            {
                SelectedStation.AirportConditionsBeforeFreeText = val;
                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            });

            viewModel.Definitions.ToObservableChangeSet().AutoRefresh(x => x.Enabled).Bind(out var changes).Subscribe(
                _ =>
                {
                    SelectedStation.AirportConditionDefinitions.Clear();
                    SelectedStation.AirportConditionDefinitions.AddRange(changes);
                    if (_sessionManager.CurrentProfile != null)
                        _profileRepository.Save(_sessionManager.CurrentProfile);
                });

            viewModel.Definitions.CollectionChanged += (_, _) =>
            {
                var idx = 0;
                SelectedStation.AirportConditionDefinitions.Clear();
                foreach (var item in viewModel.Definitions)
                {
                    item.Ordinal = ++idx;
                    SelectedStation.AirportConditionDefinitions.Add(item);
                }

                if (_sessionManager.CurrentProfile != null)
                    _profileRepository.Save(_sessionManager.CurrentProfile);
            };
        }

        await dlg.ShowDialog((Window)DialogOwner);

        MonitorOnlineControllersIfNeeded();

        // Update the free-form text area after the dialog is closed
        PopulateAirportConditions();
    }

    /// <summary>
    /// Gets the preset the sandbox previews: the free text as it is in the editors, saved or not, and the real-world
    /// D-ATIS for a D-ATIS preset. A copy is used so the saved preset is left untouched until Save is clicked.
    /// </summary>
    private async Task<(AtisPreset Preset, char Letter)> GetPreviewPreset(AtisStation station, AtisPreset selected,
        char letter)
    {
        var preset = selected;

        if (HasUnsavedAirportConditions || HasUnsavedNotams)
        {
            preset = preset.Clone();
            if (HasUnsavedAirportConditions)
            {
                preset.AirportConditions = GetFreeText(AirportConditionsTextDocument, ReadOnlyAirportConditions);
            }

            if (HasUnsavedNotams)
            {
                preset.Notams = GetFreeText(NotamsTextDocument, ReadOnlyNotams);
            }
        }

        if (string.Equals(preset.Name, "D-ATIS", StringComparison.OrdinalIgnoreCase))
        {
            var datis = await _datisRepository.FetchAsync(station);
            preset = preset.Clone();
            preset.AirportConditions = datis.AirportConditions;
            preset.Notams = datis.Notams;

            if (datis.AtisLetter.HasValue)
            {
                letter = datis.AtisLetter.Value;
            }
        }

        return (preset, letter);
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
        if (await RefreshSandboxAtisCommand.CanExecute.FirstAsync())
        {
            await RefreshSandboxAtisCommand.Execute();
        }
    }

    private async Task HandleRecordSection(bool notams)
    {
        try
        {
            if (DialogOwner is not Window owner || SelectedStation == null || SelectedPreset == null)
                return;

            var metar = GetSandboxMetar();
            if (metar == null || IsExternalPreset)
            {
                await MessageBox.ShowDialog(owner,
                    IsExternalPreset
                        ? "Recording isn't available for presets that use an external ATIS generator."
                        : "Enter or fetch a METAR first, so the sandbox knows what the section will say.",
                    "Record", MessageBoxButton.Ok, MessageBoxIcon.Information);
                return;
            }

            var letter = (char)_random.Next(SelectedStation.CodeRange.Low, SelectedStation.CodeRange.High + 1);
            var (preset, _) = await GetPreviewPreset(SelectedStation, SelectedPreset, letter);
            var sections = await _atisBuilder.BuildVoiceSectionText(SelectedStation, preset, letter, metar,
                CancellationToken.None);
            var spoken = notams ? sections.Notams : sections.AirportConditions;
            if (string.IsNullOrWhiteSpace(spoken))
            {
                await MessageBox.ShowDialog(owner,
                    $"There are no {(notams ? "NOTAMs" : "airport conditions")} to record.", "Record",
                    MessageBoxButton.Ok, MessageBoxIcon.Information);
                return;
            }

            var window = _windowFactory.CreateVoiceRecordAtisDialog();
            if (window.DataContext is not VoiceRecordAtisDialogViewModel vm)
                return;

            vm.SpokenTextSource = this;
            vm.ScriptHeader = notams ? "NOTAMs Script:" : "Airport Conditions Script:";
            vm.MinimumRecordingDuration = TimeSpan.Zero;
            vm.TextScript = spoken;
            window.Topmost = owner.Topmost;

            var existing = notams ? _recordedNotams : _recordedAirportConditions;
            if (existing != null)
            {
                vm.SetPreviousRecording(existing.Pcm);
            }

            if (!await window.ShowDialog<bool>(owner) || vm.AudioBuffer.Length == 0)
                return;

            SetRecordedSection(notams, new RecordedSection(vm.AudioBuffer, spoken));
            if (await RefreshSandboxAtisCommand.CanExecute.FirstAsync())
            {
                await RefreshSandboxAtisCommand.Execute();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to record sandbox section");
        }
    }

    /// <summary>
    /// Gets the recordings that still match what the ATIS would say, dropping any that no longer do.
    /// </summary>
    private async Task<VoiceSectionRecordings?> GetCurrentSectionRecordings(AtisPreset preset, char letter,
        DecodedMetar metar, CancellationToken cancellationToken)
    {
        if (_recordedAirportConditions == null && _recordedNotams == null)
            return null;

        var sections = await _atisBuilder.BuildVoiceSectionText(SelectedStation!, preset, letter, metar,
            cancellationToken);

        // A changed section no longer matches its recording, so discard it.
        if (_recordedAirportConditions != null && _recordedAirportConditions.SpokenText != sections.AirportConditions)
        {
            SetRecordedSection(notams: false, null);
        }

        if (_recordedNotams != null && _recordedNotams.SpokenText != sections.Notams)
        {
            SetRecordedSection(notams: true, null);
        }

        return _recordedAirportConditions == null && _recordedNotams == null
            ? null
            : new VoiceSectionRecordings(_recordedAirportConditions?.Pcm, _recordedNotams?.Pcm);
    }

    private DecodedMetar? GetSandboxMetar()
    {
        return string.IsNullOrWhiteSpace(SandboxMetar) ? null : _metarDecoder.ParseNotStrict(SandboxMetar);
    }

    private void MonitorOnlineControllersIfNeeded()
    {
        if (SelectedStation != null &&
            (StaticDefinitionFilter.HasConditions(SelectedStation.NotamDefinitions) ||
             StaticDefinitionFilter.HasConditions(SelectedStation.AirportConditionDefinitions)))
        {
            _vatsimDataService.Monitor();
        }
    }

    private async Task HandleSelectedPresetChanged(AtisPreset? preset)
    {
        if (preset == null || DialogOwner == null || _revertingPreset)
            return;

        if (preset != _previousPreset)
        {
            if (HasUnsavedNotams || HasUnsavedAirportConditions)
            {
                var result = await MessageBox.ShowDialog((Window)DialogOwner,
                        "You have unsaved Airport Conditions or NOTAMs. Would you like to save them first?",
                        "Confirm", MessageBoxButton.YesNoCancel, MessageBoxIcon.Information);

                if (result is MessageBoxResult.Cancel or MessageBoxResult.None)
                {
                    // put the dropdown back on the preset that's still selected
                    _revertingPreset = true;
                    try
                    {
                        PresetSelectionReverted?.Invoke();
                    }
                    finally
                    {
                        _revertingPreset = false;
                    }

                    return;
                }

                if (result == MessageBoxResult.Yes)
                {
                    SaveNotamsTextCommand.Execute().Subscribe();
                    SaveAirportConditionsTextCommand.Execute().Subscribe();
                }
            }
        }

        SelectedPreset = preset;
        _previousPreset = preset;

        PopulateAirportConditions(presetChanged: true);
        PopulateNotams(presetChanged: true);

        HasUnsavedNotams = false;
        HasUnsavedAirportConditions = false;
    }

    private async Task HandleFetchSandboxMetar()
    {
        if (SelectedStation == null || string.IsNullOrEmpty(SelectedStation.Identifier))
            return;

        var metar = await _metarRepository.GetMetar(SelectedStation.Identifier, monitor: false,
            triggerMessageBus: false, customUrl: SelectedStation.CustomMetarUrl);
        SandboxMetar = metar?.RawMetar;
    }

    private void LoadContractionData()
    {
        if (SelectedStation == null)
            return;

        ContractionCompletionData.Clear();

        foreach (var contraction in SelectedStation.Contractions.ToList())
        {
            if (contraction is { VariableName: not null, Voice: not null })
                ContractionCompletionData.Add(new AutoCompletionData(contraction.VariableName, contraction.Voice));
        }
    }

    private void PopulateNotams(bool presetChanged = false)
    {
        if (NotamsTextDocument == null)
            return;

        if (SelectedStation == null || SelectedPreset == null)
            return;

        // Retrieve and sort enabled static NOTAM definitions by their ordinal value.
        var staticDefinitions = StaticDefinitionFilter.GetActive(
            SelectedStation.NotamDefinitions, _vatsimDataService.OnlineControllers, GetSandboxMetar(),
            SelectedStation.AtisFormat, runways: ActiveRunways.From(SelectedPreset));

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

        // Clear the list of read-only NOTAM text segments.
        ReadOnlyNotams.Clear();

        // Start with an empty document.
        NotamsTextDocument.Text = "";

        // Reset offset
        _notamFreeTextOffset = 0;

        // The separator is only added after the last static definition when free text follows it.
        var freeTextFollows = SelectedStation.NotamsBeforeFreeText &&
                              (!string.IsNullOrWhiteSpace(_previousFreeTextNotams) || !string.IsNullOrWhiteSpace(SelectedPreset.Notams));
        var staticDefinitionsString = StaticDefinitionJoiner.Join(
            staticDefinitions, SelectedStation.NotamsSeparator, trimTrailingPeriod: true, terminate: !freeTextFollows);

        // Insert static definitions before free-text
        if (SelectedStation.NotamsBeforeFreeText)
        {
            if (staticDefinitions.Count > 0)
            {
                if (freeTextFollows)
                {
                    staticDefinitionsString += StaticDefinitionJoiner.Normalize(SelectedStation.NotamsSeparator);
                }

                // Insert static definitions
                NotamsTextDocument.Insert(0, staticDefinitionsString);

                // Mark static definitions segment as readonly
                ReadOnlyNotams.Add(new TextSegment
                {
                    StartOffset = 0, Length = staticDefinitionsString.Length
                });

                _notamFreeTextOffset = staticDefinitionsString.Length;
            }

            // Insert free-text after static definitions
            if (!string.IsNullOrEmpty(_previousFreeTextNotams))
            {
                NotamsTextDocument.Insert(_notamFreeTextOffset, _previousFreeTextNotams.Trim());
            }
            else if (!string.IsNullOrEmpty(SelectedPreset.Notams))
            {
                NotamsTextDocument.Insert(_notamFreeTextOffset, SelectedPreset.Notams);
            }
        }
        else
        {
            var freeText = !string.IsNullOrEmpty(_previousFreeTextNotams)
                ? _previousFreeTextNotams.Trim()
                : SelectedPreset.Notams?.Trim();

            if (!string.IsNullOrEmpty(freeText))
            {
                var addSpace = staticDefinitions.Count > 0;
                NotamsTextDocument.Insert(0, freeText + (addSpace ? " " : ""));
                _notamFreeTextOffset = freeText.Length + (addSpace ? 1 : 0);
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
        if (AirportConditionsTextDocument == null || SelectedStation == null || SelectedPreset == null)
            return;

        // Retrieve and sort enabled static airport conditions by their ordinal value.
        var staticDefinitions = StaticDefinitionFilter.GetActive(
            SelectedStation.AirportConditionDefinitions, _vatsimDataService.OnlineControllers, GetSandboxMetar(),
            SelectedStation.AtisFormat, runways: ActiveRunways.From(SelectedPreset));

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

        // Clear the list of read-only NOTAM text segments.
        ReadOnlyAirportConditions.Clear();

        // Start with an empty document.
        AirportConditionsTextDocument.Text = "";

        // Reset offset
        _airportConditionsFreeTextOffset = 0;

        // The separator is only added after the last static definition when free text follows it.
        var freeTextFollows = SelectedStation.AirportConditionsBeforeFreeText &&
                              (!string.IsNullOrWhiteSpace(_previousFreeTextAirportConditions) || !string.IsNullOrWhiteSpace(SelectedPreset.AirportConditions));
        var staticDefinitionsString = StaticDefinitionJoiner.Join(
            staticDefinitions, SelectedStation.AirportConditionsSeparator, trimTrailingPeriod: true, terminate: !freeTextFollows);

        // Insert static definitions before free-text
        if (SelectedStation.AirportConditionsBeforeFreeText)
        {
            if (staticDefinitions.Count > 0)
            {
                if (freeTextFollows)
                {
                    staticDefinitionsString += StaticDefinitionJoiner.Normalize(SelectedStation.AirportConditionsSeparator);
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
                AirportConditionsTextDocument.Insert(_airportConditionsFreeTextOffset, _previousFreeTextAirportConditions.Trim());
            }
            else if (!string.IsNullOrEmpty(SelectedPreset.AirportConditions))
            {
                AirportConditionsTextDocument.Insert(_airportConditionsFreeTextOffset, SelectedPreset.AirportConditions);
            }
        }
        else
        {
            var freeText = !string.IsNullOrEmpty(_previousFreeTextAirportConditions)
                ? _previousFreeTextAirportConditions.Trim()
                : SelectedPreset.AirportConditions?.Trim();

            if (!string.IsNullOrEmpty(freeText))
            {
                var addSpace = staticDefinitions.Count > 0;
                AirportConditionsTextDocument.Insert(0, freeText + (addSpace ? " " : ""));
                _airportConditionsFreeTextOffset = freeText.Length + (addSpace ? 1 : 0);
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

    /// <summary>
    /// A recording of a voice ATIS section and the spoken text it was recorded for.
    /// </summary>
    /// <param name="Pcm">The recorded audio.</param>
    /// <param name="SpokenText">The spoken text at the time of recording.</param>
    private sealed record RecordedSection(byte[] Pcm, string SpokenText);
}
