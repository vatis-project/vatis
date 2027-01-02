// <copyright file="FormattingViewModel.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using ReactiveUI;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Events;
using Vatsim.Vatis.Profiles;
using Vatsim.Vatis.Profiles.AtisFormat.Nodes;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Sessions;
using Vatsim.Vatis.Ui.Common;
using Vatsim.Vatis.Ui.Controls;
using Vatsim.Vatis.Ui.Dialogs;
using Vatsim.Vatis.Ui.Dialogs.MessageBox;

namespace Vatsim.Vatis.Ui.ViewModels.AtisConfiguration;

/// <summary>
/// Represents the view model for formatting configuration within the ATIS system.
/// </summary>
public class FormattingViewModel : ReactiveViewModelBase, IDisposable
{
    private const string QfeElevationToken = "{qfe|ELEVATION_FT}";

    private readonly CompositeDisposable _disposables = [];
    private readonly IProfileRepository _profileRepository;
    private readonly ISessionManager _sessionManager;
    private readonly IWindowFactory _windowFactory;
    private readonly ChangeTracker _changeTracker = new();
    private ObservableCollection<string>? _formattingOptions;
    private AtisStation? _selectedStation;
    private bool _hasUnsavedChanges;
    private string? _selectedFormattingOption;
    private ObservableCollection<FormattingPage> _formattingPages = [];
    private FormattingPage? _selectedFormattingPageItem;
    private int _selectedFormattingPage;
    private string? _routineObservationTime;
    private string? _observationTimeTextTemplate;
    private string? _observationTimeVoiceTemplate;
    private string? _atisTimeTextTemplate;
    private string? _atisTimeVoiceTemplate;
    private bool _speakWindSpeedLeadingZero;
    private bool _speakWindSpeedGroupFormat;
    private bool _magneticVariationEnabled;
    private string? _magneticVariationValue;
    private string? _standardWindTextTemplate;
    private string? _standardWindVoiceTemplate;
    private string? _standardGustWindTextTemplate;
    private string? _standardGustWindVoiceTemplate;
    private string? _variableWindTextTemplate;
    private string? _variableWindVoiceTemplate;
    private string? _variableGustWindTextTemplate;
    private string? _variableGustWindVoiceTemplate;
    private string? _variableDirectionWindTextTemplate;
    private string? _variableDirectionWindVoiceTemplate;
    private string? _calmWindTextTemplate;
    private string? _calmWindVoiceTemplate;
    private string? _calmWindSpeed;
    private string? _visibilityTextTemplate;
    private string? _visibilityVoiceTemplate;
    private string? _presentWeatherTextTemplate;
    private string? _presentWeatherVoiceTemplate;
    private string? _recentWeatherTextTemplate;
    private string? _recentWeatherVoiceTemplate;
    private string? _cloudsTextTemplate;
    private string? _cloudsVoiceTemplate;
    private string _cloudsTextLayerSeparator = " ";
    private string _cloudsTextLayerSeparatorOption = "Default (Space)";
    private string _cloudsTextLayerSeparatorCustom = string.Empty;
    private string? _temperatureTextTemplate;
    private string? _temperatureVoiceTemplate;
    private string? _dewpointTextTemplate;
    private string? _dewpointVoiceTemplate;
    private string? _altimeterTextTemplate;
    private string? _altimeterVoiceTemplate;
    private string? _closingStatementTextTemplate;
    private string? _closingStatementVoiceTemplate;
    private string? _notamsTextTemplate;
    private string? _notamsVoiceTemplate;
    private string? _visibilityCavokVoice;
    private ObservableCollection<TextOverrideMeta>? _visibilityFractionVoice;
    private ObservableCollection<TextOverrideMeta>? _rvrVoicePhrases;
    private ObservableCollection<VariableFormatMeta>? _cloudAltitudeFormats;
    private string? _visibilityCavokText;
    private string? _rvrSpokenText;
    private string? _rvrTextTemplate;
    private string? _rvrVoiceTemplate;
    private string? _rvrTendencyNeutralText;
    private string? _rvrTendencyGoingUpText;
    private string? _rvrTendencyGoingDownText;
    private bool _isSelectedCeilingLayersInitialized;
    private ObservableCollection<string>? _selectedCeilingLayers;
    private string? _cloudCeilingLayerPrefixTextAtis;
    private bool _cloudsIdentifyCeilingLayerTextAtis;
    private bool _cloudsIdentifyCeilingLayer;
    private bool _cloudsConvertToMetric;
    private string? _undeterminedLayerAltitudeText;
    private string? _undeterminedLayerAltitudeVoice;
    private string? _undeterminedVerticalVisibilityText;
    private string? _undeterminedVerticalVisibilityVoice;
    private string? _automaticCbDetectionText;
    private string? _automaticCbDetectionVoice;
    private bool _cloudHeightAltitudeInHundreds;
    private bool _temperatureUsePlusPrefix;
    private bool _temperatureSpeakLeadingZero;
    private bool _dewpointUsePlusPrefix;
    private bool _dewpointSpeakLeadingZero;
    private bool _altimeterSpeakDecimal;
    private string? _nosigTextValue;
    private string? _nosigVoiceValue;
    private string? _becomingTextValue;
    private string? _becomingVoiceValue;
    private string? _temporaryTextValue;
    private string? _temporaryVoiceValue;
    private string? _trendTemplateText;
    private string? _trendTemplateVoice;
    private string? _trendNotAvailableText;
    private string? _trendNotAvailableVoice;
    private string? _trendWindStandardText;
    private string? _trendWindStandardVoice;
    private string? _trendWindStandardGustText;
    private string? _trendWindStandardGustVoice;
    private string? _trendWindVariableText;
    private string? _trendWindVariableVoice;
    private string? _trendWindVariableGustText;
    private string? _trendWindVariableGustVoice;
    private string? _trendVisibilityTextTemplate;
    private string? _trendVisibilityVoiceTemplate;
    private string? _trendCavokText;
    private string? _trendCavokVoice;
    private ObservableCollection<PresentWeatherMeta>? _trendPresentWeatherTypes;
    private ObservableCollection<CloudTypeMeta>? _trendCloudTypes;
    private string? _trendCloudsTextTemplate;
    private string? _trendCloudsVoiceTemplate;
    private string _trendCloudsTextLayerSeparator = " ";
    private string _trendCloudsTextLayerSeparatorOption = "Default (Space)";
    private string _trendCloudsTextLayerSeparatorCustom = string.Empty;
    private ObservableCollection<RunwayConditionTermMeta>? _runwayConditionTerms;
    private string? _runwayConditionText;
    private string? _runwayConditionVoice;
    private string? _remarkWindText;
    private string? _remarkWindVoice;
    private string? _densityAltitudeText;
    private string? _densityAltitudeVoice;
    private string _densityAltitudeTextStyle = nameof(NumberStyle.Default);
    private string? _densityAltitudeTextSuffix;
    private string _densityAltitudeVoiceStyle = nameof(NumberStyle.Default);
    private string? _densityAltitudeVoiceSuffix;
    private string? _autoObservationText;
    private string? _autoObservationVoice;
    private string? _runwayWindShearText;
    private string? _runwayWindShearVoice;
    private string? _allRunwayWindShearText;
    private string? _allRunwayWindShearVoice;
    private bool _closingStatementAutoIncludeClosingStatement;
    private ObservableCollection<TransitionLevelMeta>? _transitionLevelMetas;
    private string? _transitionLevelTextTemplate;
    private string? _transitionLevelVoiceTemplate;
    private string? _transitionLevelAirports;
    private ObservableCollection<PresentWeatherMeta>? _presentWeatherTypes;
    private ObservableCollection<CloudTypeMeta>? _cloudTypes;
    private ObservableCollection<ConvectiveCloudTypeMeta>? _convectiveCloudTypes;
    private ObservableCollection<VisibilityDirectionMeta>? _visibilityDirections;
    private ObservableCollection<VisibilityFormatRule>? _visibilityTextRules;
    private IReadOnlyList<VisibilityFormatPreview> _visibilityFormatRulesPreview = [];
    private ObservableCollection<VariableFormatMeta>? _altimeterVariableFormats;
    private ObservableCollection<VariableFormatMeta>? _windVariableFormats;
    private ObservableCollection<VariableFormatMeta>? _temperatureVariableFormats;
    private ObservableCollection<VariableFormatMeta>? _dewpointVariableFormats;
    private ObservableCollection<TextOverrideMeta>? _rvrTendencyTexts;
    private string _presentWeatherSearchTerm = string.Empty;
    private ObservableCollection<PresentWeatherMeta>? _filteredPresentWeatherTypes;
    private bool _presentWeatherFilterAcronym = true;
    private bool _presentWeatherFilterText;
    private bool _presentWeatherFilterSpoken;

    /// <summary>
    /// Initializes a new instance of the <see cref="FormattingViewModel"/> class.
    /// </summary>
    /// <param name="windowFactory">An instance of <see cref="IWindowFactory"/> for creating windows in the UI layer.</param>
    /// <param name="profileRepository">An instance of <see cref="IProfileRepository"/> for managing user profiles.</param>
    /// <param name="sessionManager">An instance of <see cref="ISessionManager"/> for managing session-related data and operations.</param>
    public FormattingViewModel(
        IWindowFactory windowFactory,
        IProfileRepository profileRepository,
        ISessionManager sessionManager)
    {
        _windowFactory = windowFactory;
        _profileRepository = profileRepository;
        _sessionManager = sessionManager;

        FormattingOptions = [];

        AtisStationChanged = ReactiveCommand.Create<AtisStation>(HandleAtisStationChanged);
        TemplateVariableClicked = ReactiveCommand.Create<string>(HandleTemplateVariableClicked);
        CellEditEndingCommand = ReactiveCommand.Create<DataGridCellEndEditEventArgEx>(HandleCellEditEnding);
        AddTransitionLevelCommand = ReactiveCommand.CreateFromTask(HandleAddTransitionLevel);
        AddVisibilityFormatRuleCommand = ReactiveCommand.Create(HandleAddVisibilityFormatRule);
        DeleteVisibilityFormatRuleCommand = ReactiveCommand.Create<VisibilityFormatRule>(HandleDeleteVisibilityFormatRule);
        DeleteTransitionLevelCommand =
            ReactiveCommand.CreateFromTask<TransitionLevelMeta>(HandleDeleteTransitionLevel);

        _changeTracker.HasUnsavedChangesObservable.ObserveOn(RxSchedulers.MainThreadScheduler).Subscribe(hasUnsavedChanges =>
        {
            HasUnsavedChanges = hasUnsavedChanges;
        }).DisposeWith(_disposables);

        _disposables.Add(AtisStationChanged);
        _disposables.Add(TemplateVariableClicked);
        _disposables.Add(CellEditEndingCommand);
        _disposables.Add(AddTransitionLevelCommand);
        _disposables.Add(AddVisibilityFormatRuleCommand);
        _disposables.Add(DeleteVisibilityFormatRuleCommand);
        _disposables.Add(DeleteTransitionLevelCommand);
    }

    /// <summary>
    /// Gets or sets the dialog owner used for displaying dialogs within the view model.
    /// </summary>
    public IDialogOwner? DialogOwner { get; set; }

    /// <summary>
    /// Gets the command executed when the ATIS station changes.
    /// </summary>
    public ReactiveCommand<AtisStation, Unit> AtisStationChanged { get; }

    /// <summary>
    /// Gets the command executed when a template variable is clicked.
    /// </summary>
    public ReactiveCommand<string, Unit> TemplateVariableClicked { get; }

    /// <summary>
    /// Gets the command executed when cell editing ends in a data grid.
    /// </summary>
    public ReactiveCommand<DataGridCellEndEditEventArgEx, Unit> CellEditEndingCommand { get; }

    /// <summary>
    /// Gets the command used to add a visibility text rule.
    /// </summary>
    public ReactiveCommand<Unit, Unit> AddVisibilityFormatRuleCommand { get; }

    /// <summary>
    /// Gets the command used to delete a visibility text rule.
    /// </summary>
    public ReactiveCommand<VisibilityFormatRule, Unit> DeleteVisibilityFormatRuleCommand { get; }

    /// <summary>
    /// Gets the command used to add a transition level in the view model.
    /// </summary>
    public ReactiveCommand<Unit, Unit> AddTransitionLevelCommand { get; }

    /// <summary>
    /// Gets the command used to delete a transition level from the configuration.
    /// </summary>
    public ReactiveCommand<TransitionLevelMeta, Unit> DeleteTransitionLevelCommand { get; }

    /// <summary>
    /// Gets or sets the collection of formatting options available in the view model.
    /// </summary>
    public ObservableCollection<string>? FormattingOptions
    {
        get => _formattingOptions;
        set => this.RaiseAndSetIfChanged(ref _formattingOptions, value);
    }

    /// <summary>
    /// Gets the selected ATIS station.
    /// </summary>
    public AtisStation? SelectedStation
    {
        get => _selectedStation;
        private set => this.RaiseAndSetIfChanged(ref _selectedStation, value);
    }

    /// <summary>
    /// Gets a value indicating whether there are unsaved changes.
    /// </summary>
    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        private set => this.RaiseAndSetIfChanged(ref _hasUnsavedChanges, value);
    }

    /// <summary>
    /// Gets or sets the currently selected formatting option from the collection.
    /// </summary>
    public string? SelectedFormattingOption
    {
        get
        {
            return _selectedFormattingOption;
        }

        set
        {
            if (_selectedFormattingOption == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedFormattingOption, value);
            UpdateFormattingPages();
        }
    }

    /// <summary>
    /// Gets the pages of the selected component. Empty if the component has a single page.
    /// </summary>
    public ObservableCollection<FormattingPage> FormattingPages
    {
        get
        {
            return _formattingPages;
        }

        private set
        {
            this.RaiseAndSetIfChanged(ref _formattingPages, value);
            this.RaisePropertyChanged(nameof(HasFormattingPages));
        }
    }

    /// <summary>
    /// Gets a value indicating whether the selected component has more than one page.
    /// </summary>
    public bool HasFormattingPages => FormattingPages.Count > 0;

    /// <summary>
    /// Gets or sets the selected page of the selected component.
    /// </summary>
    public FormattingPage? SelectedFormattingPageItem
    {
        get
        {
            return _selectedFormattingPageItem;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _selectedFormattingPageItem, value);
            if (value != null)
            {
                SelectedFormattingPage = value.Index;
            }
        }
    }

    /// <summary>
    /// Gets the index of the page shown for the selected component.
    /// </summary>
    public int SelectedFormattingPage
    {
        get => _selectedFormattingPage;
        private set => this.RaiseAndSetIfChanged(ref _selectedFormattingPage, value);
    }

    /// <summary>
    /// Gets or sets the routine observation time.
    /// </summary>
    public string? RoutineObservationTime
    {
        get
        {
            return _routineObservationTime;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _routineObservationTime, value);
            _changeTracker.TrackChange(nameof(RoutineObservationTime), value);
        }
    }

    /// <summary>
    /// Gets or sets the observation time text template.
    /// </summary>
    public string? ObservationTimeTextTemplate
    {
        get
        {
            return _observationTimeTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _observationTimeTextTemplate, value);
            _changeTracker.TrackChange(nameof(ObservationTimeTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the observation time voice template.
    /// </summary>
    public string? ObservationTimeVoiceTemplate
    {
        get
        {
            return _observationTimeVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _observationTimeVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(ObservationTimeVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the ATIS issue time text template.
    /// </summary>
    public string? AtisTimeTextTemplate
    {
        get
        {
            return _atisTimeTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _atisTimeTextTemplate, value);
            _changeTracker.TrackChange(nameof(AtisTimeTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the ATIS issue time voice template.
    /// </summary>
    public string? AtisTimeVoiceTemplate
    {
        get
        {
            return _atisTimeVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _atisTimeVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(AtisTimeVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to speak wind speed leading zero.
    /// </summary>
    public bool SpeakWindSpeedLeadingZero
    {
        get
        {
            return _speakWindSpeedLeadingZero;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _speakWindSpeedLeadingZero, value);
            _changeTracker.TrackChange(nameof(SpeakWindSpeedLeadingZero), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to speak wind speed in group format.
    /// </summary>
    public bool SpeakWindSpeedGroupFormat
    {
        get
        {
            return _speakWindSpeedGroupFormat;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _speakWindSpeedGroupFormat, value);
            _changeTracker.TrackChange(nameof(SpeakWindSpeedGroupFormat), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether magnetic variation is enabled.
    /// </summary>
    public bool MagneticVariationEnabled
    {
        get
        {
            return _magneticVariationEnabled;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _magneticVariationEnabled, value);
            _changeTracker.TrackChange(nameof(MagneticVariationEnabled), value);
        }
    }

    /// <summary>
    /// Gets or sets the magnetic variation value.
    /// </summary>
    public string? MagneticVariationValue
    {
        get
        {
            return _magneticVariationValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _magneticVariationValue, value);
            _changeTracker.TrackChange(nameof(MagneticVariationValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the standard wind text template.
    /// </summary>
    public string? StandardWindTextTemplate
    {
        get
        {
            return _standardWindTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _standardWindTextTemplate, value);
            _changeTracker.TrackChange(nameof(StandardWindTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the standard wind voice template.
    /// </summary>
    public string? StandardWindVoiceTemplate
    {
        get
        {
            return _standardWindVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _standardWindVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(StandardWindVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the standard gust wind text template.
    /// </summary>
    public string? StandardGustWindTextTemplate
    {
        get
        {
            return _standardGustWindTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _standardGustWindTextTemplate, value);
            _changeTracker.TrackChange(nameof(StandardGustWindTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the standard gust wind voice template.
    /// </summary>
    public string? StandardGustWindVoiceTemplate
    {
        get
        {
            return _standardGustWindVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _standardGustWindVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(StandardGustWindVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the variable wind text template.
    /// </summary>
    public string? VariableWindTextTemplate
    {
        get
        {
            return _variableWindTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _variableWindTextTemplate, value);
            _changeTracker.TrackChange(nameof(VariableWindTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the variable wind voice template.
    /// </summary>
    public string? VariableWindVoiceTemplate
    {
        get
        {
            return _variableWindVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _variableWindVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(VariableWindVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the variable gust wind text template.
    /// </summary>
    public string? VariableGustWindTextTemplate
    {
        get
        {
            return _variableGustWindTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _variableGustWindTextTemplate, value);
            _changeTracker.TrackChange(nameof(VariableGustWindTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the variable gust wind voice template.
    /// </summary>
    public string? VariableGustWindVoiceTemplate
    {
        get
        {
            return _variableGustWindVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _variableGustWindVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(VariableGustWindVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the variable direction wind text template.
    /// </summary>
    public string? VariableDirectionWindTextTemplate
    {
        get
        {
            return _variableDirectionWindTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _variableDirectionWindTextTemplate, value);
            _changeTracker.TrackChange(nameof(VariableDirectionWindTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the variable direction wind voice template.
    /// </summary>
    public string? VariableDirectionWindVoiceTemplate
    {
        get
        {
            return _variableDirectionWindVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _variableDirectionWindVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(VariableDirectionWindVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the calm wind text template.
    /// </summary>
    public string? CalmWindTextTemplate
    {
        get
        {
            return _calmWindTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _calmWindTextTemplate, value);
            _changeTracker.TrackChange(nameof(CalmWindTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the calm wind voice template.
    /// </summary>
    public string? CalmWindVoiceTemplate
    {
        get
        {
            return _calmWindVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _calmWindVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(CalmWindVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the calm wind speed.
    /// </summary>
    public string? CalmWindSpeed
    {
        get
        {
            return _calmWindSpeed;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _calmWindSpeed, value);
            _changeTracker.TrackChange(nameof(CalmWindSpeed), value);
        }
    }

    /// <summary>
    /// Gets or sets the visibility text template.
    /// </summary>
    public string? VisibilityTextTemplate
    {
        get
        {
            return _visibilityTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _visibilityTextTemplate, value);
            _changeTracker.TrackChange(nameof(VisibilityTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the visibility voice template.
    /// </summary>
    public string? VisibilityVoiceTemplate
    {
        get
        {
            return _visibilityVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _visibilityVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(VisibilityVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the present weather text template.
    /// </summary>
    public string? PresentWeatherTextTemplate
    {
        get
        {
            return _presentWeatherTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _presentWeatherTextTemplate, value);
            _changeTracker.TrackChange(nameof(PresentWeatherTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the present weather voice template.
    /// </summary>
    public string? PresentWeatherVoiceTemplate
    {
        get
        {
            return _presentWeatherVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _presentWeatherVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(PresentWeatherVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the recent weather text template.
    /// </summary>
    public string? RecentWeatherTextTemplate
    {
        get
        {
            return _recentWeatherTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _recentWeatherTextTemplate, value);
            _changeTracker.TrackChange(nameof(RecentWeatherTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the recent weather voice template.
    /// </summary>
    public string? RecentWeatherVoiceTemplate
    {
        get
        {
            return _recentWeatherVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _recentWeatherVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(RecentWeatherVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the clouds text template.
    /// </summary>
    public string? CloudsTextTemplate
    {
        get
        {
            return _cloudsTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsTextTemplate, value);
            _changeTracker.TrackChange(nameof(CloudsTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the clouds voice template.
    /// </summary>
    public string? CloudsVoiceTemplate
    {
        get
        {
            return _cloudsVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(CloudsVoiceTemplate), value);
        }
    }

    /// <summary>
    /// The separator choices offered by the layer separator drop-downs.
    /// </summary>
    public IReadOnlyList<string> LayerSeparatorOptions { get; } = ["Default (Space)", "Line break", "Custom"];

    /// <summary>
    /// Maps a drop-down choice to the separator it stands for.
    /// </summary>
    private static string? SeparatorForOption(string option, string defaultSeparator, string custom) => option switch
    {
        "Default (Space)" => defaultSeparator,
        "Line break" => "\n",
        "Custom" => custom,
        _ => null,
    };

    /// <summary>
    /// Describes a separator value as a drop-down choice and, when custom, as free text.
    /// </summary>
    private static (string Option, string Custom) DescribeLayerSeparator(string separator, string defaultSeparator)
    {
        if (separator == defaultSeparator)
        {
            return ("Default (Space)", string.Empty);
        }

        if (separator == "\n")
        {
            return ("Line break", string.Empty);
        }

        return ("Custom", separator);
    }

    /// <summary>
    /// Gets or sets the separator placed between cloud layers in the text ATIS.
    /// </summary>
    public string CloudsTextLayerSeparator
    {
        get => _cloudsTextLayerSeparator;
        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsTextLayerSeparator, value);
            _changeTracker.TrackChange(nameof(CloudsTextLayerSeparator), value);
        }
    }

    /// <summary>
    /// Gets or sets the drop-down choice describing the text layer separator.
    /// </summary>
    public string CloudsTextLayerSeparatorOption
    {
        get => _cloudsTextLayerSeparatorOption;
        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsTextLayerSeparatorOption, value);

            var separator = SeparatorForOption(value, " ", CloudsTextLayerSeparatorCustom);
            if (separator != null)
            {
                CloudsTextLayerSeparator = separator;
            }
        }
    }

    /// <summary>
    /// Gets or sets the free-text layer separator shown when the choice is Custom.
    /// </summary>
    public string CloudsTextLayerSeparatorCustom
    {
        get => _cloudsTextLayerSeparatorCustom;
        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsTextLayerSeparatorCustom, value);

            if (CloudsTextLayerSeparatorOption == "Custom")
            {
                CloudsTextLayerSeparator = value;
            }
        }
    }

    /// <summary>
    /// Gets or sets the temperature text template.
    /// </summary>
    public string? TemperatureTextTemplate
    {
        get
        {
            return _temperatureTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _temperatureTextTemplate, value);
            _changeTracker.TrackChange(nameof(TemperatureTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the temperature voice template.
    /// </summary>
    public string? TemperatureVoiceTemplate
    {
        get
        {
            return _temperatureVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _temperatureVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(TemperatureVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the dewpoint text template.
    /// </summary>
    public string? DewpointTextTemplate
    {
        get
        {
            return _dewpointTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _dewpointTextTemplate, value);
            _changeTracker.TrackChange(nameof(DewpointTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the dewpoint voice template.
    /// </summary>
    public string? DewpointVoiceTemplate
    {
        get
        {
            return _dewpointVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _dewpointVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(DewpointVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the altimeter text template.
    /// </summary>
    public string? AltimeterTextTemplate
    {
        get
        {
            return _altimeterTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _altimeterTextTemplate, value);
            _changeTracker.TrackChange(nameof(AltimeterTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the altimeter voice template.
    /// </summary>
    public string? AltimeterVoiceTemplate
    {
        get
        {
            return _altimeterVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _altimeterVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(AltimeterVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the closing statement text template.
    /// </summary>
    public string? ClosingStatementTextTemplate
    {
        get
        {
            return _closingStatementTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _closingStatementTextTemplate, value);
            _changeTracker.TrackChange(nameof(ClosingStatementTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the closing statement voice template.
    /// </summary>
    public string? ClosingStatementVoiceTemplate
    {
        get
        {
            return _closingStatementVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _closingStatementVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(ClosingStatementVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the NOTAMs text template.
    /// </summary>
    public string? NotamsTextTemplate
    {
        get
        {
            return _notamsTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _notamsTextTemplate, value);
            _changeTracker.TrackChange(nameof(NotamsTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the NOTAMs voice template.
    /// </summary>
    public string? NotamsVoiceTemplate
    {
        get
        {
            return _notamsVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _notamsVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(NotamsVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the CAVOK voice value.
    /// </summary>
    public string? VisibilityCavokVoice
    {
        get
        {
            return _visibilityCavokVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _visibilityCavokVoice, value);
            _changeTracker.TrackChange(nameof(VisibilityCavokVoice), value);
            UpdateVisibilityFormatRulesPreview();
        }
    }

    /// <summary>
    /// Gets or sets the CAVOK text value.
    /// </summary>
    public string? VisibilityCavokText
    {
        get
        {
            return _visibilityCavokText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _visibilityCavokText, value);
            _changeTracker.TrackChange(nameof(VisibilityCavokText), value);
            UpdateVisibilityFormatRulesPreview();
        }
    }

    /// <summary>
    /// Gets or sets the spoken text used to announce runway visual range.
    /// </summary>
    public string? RvrSpokenText
    {
        get
        {
            return _rvrSpokenText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _rvrSpokenText, value);
            _changeTracker.TrackChange(nameof(RvrSpokenText), value);
        }
    }

    /// <summary>
    /// Gets or sets the RVR text template.
    /// </summary>
    public string? RvrTextTemplate
    {
        get
        {
            return _rvrTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _rvrTextTemplate, value);
            _changeTracker.TrackChange(nameof(RvrTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the RVR voice template.
    /// </summary>
    public string? RvrVoiceTemplate
    {
        get
        {
            return _rvrVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _rvrVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(RvrVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the RVR neutral tendency text template.
    /// </summary>
    public string? RvrTendencyNeutralText
    {
        get
        {
            return _rvrTendencyNeutralText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _rvrTendencyNeutralText, value);
            _changeTracker.TrackChange(nameof(RvrTendencyNeutralText), value);
        }
    }

    /// <summary>
    /// Gets or sets the RVR going up tendency text template.
    /// </summary>
    public string? RvrTendencyGoingUpText
    {
        get
        {
            return _rvrTendencyGoingUpText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _rvrTendencyGoingUpText, value);
            _changeTracker.TrackChange(nameof(RvrTendencyGoingUpText), value);
        }
    }

    /// <summary>
    /// Gets or sets the RVR going down tendency text template.
    /// </summary>
    public string? RvrTendencyGoingDownText
    {
        get
        {
            return _rvrTendencyGoingDownText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _rvrTendencyGoingDownText, value);
            _changeTracker.TrackChange(nameof(RvrTendencyGoingDownText), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to identify ceiling layer.
    /// </summary>
    public bool CloudsIdentifyCeilingLayer
    {
        get
        {
            return _cloudsIdentifyCeilingLayer;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsIdentifyCeilingLayer, value);
            _changeTracker.TrackChange(nameof(CloudsIdentifyCeilingLayer), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating which cloud layers are considered the ceiling.
    /// </summary>
    public ObservableCollection<string>? SelectedCeilingLayers
    {
        get
        {
            return _selectedCeilingLayers;
        }

        set
        {
            if (_selectedCeilingLayers != null)
                _selectedCeilingLayers.CollectionChanged -= OnSelectedCeilingLayersChanged;

            this.RaiseAndSetIfChanged(ref _selectedCeilingLayers, value);

            if (_selectedCeilingLayers != null)
                _selectedCeilingLayers.CollectionChanged += OnSelectedCeilingLayersChanged;
        }
    }

    /// <summary>
    /// Gets or sets a value used to prefix the ceiling layer in the text ATIS.
    /// </summary>
    public string? CloudCeilingLayerPrefixTextAtis
    {
        get
        {
            return _cloudCeilingLayerPrefixTextAtis;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudCeilingLayerPrefixTextAtis, value);
            _changeTracker.TrackChange(nameof(CloudCeilingLayerPrefixTextAtis), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to identify ceiling layer in the text ATIS.
    /// </summary>
    public bool CloudsIdentifyCeilingLayerTextAtis
    {
        get
        {
            return _cloudsIdentifyCeilingLayerTextAtis;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsIdentifyCeilingLayerTextAtis, value);
            _changeTracker.TrackChange(nameof(CloudsIdentifyCeilingLayerTextAtis), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to convert clouds to metric.
    /// </summary>
    public bool CloudsConvertToMetric
    {
        get
        {
            return _cloudsConvertToMetric;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudsConvertToMetric, value);
            _changeTracker.TrackChange(nameof(CloudsConvertToMetric), value);
        }
    }

    /// <summary>
    /// Gets or sets the undetermined layer altitude text.
    /// </summary>
    public string? UndeterminedLayerAltitudeText
    {
        get
        {
            return _undeterminedLayerAltitudeText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _undeterminedLayerAltitudeText, value);
            _changeTracker.TrackChange(nameof(UndeterminedLayerAltitudeText), value);
        }
    }

    /// <summary>
    /// Gets or sets the undetermined layer altitude voice.
    /// </summary>
    public string? UndeterminedLayerAltitudeVoice
    {
        get
        {
            return _undeterminedLayerAltitudeVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _undeterminedLayerAltitudeVoice, value);
            _changeTracker.TrackChange(nameof(UndeterminedLayerAltitudeVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the undetermined vertical visibility text.
    /// </summary>
    public string? UndeterminedVerticalVisibilityText
    {
        get
        {
            return _undeterminedVerticalVisibilityText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _undeterminedVerticalVisibilityText, value);
            _changeTracker.TrackChange(nameof(UndeterminedVerticalVisibilityText), value);
        }
    }

    /// <summary>
    /// Gets or sets the undetermined vertical visibility voice.
    /// </summary>
    public string? UndeterminedVerticalVisibilityVoice
    {
        get
        {
            return _undeterminedVerticalVisibilityVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _undeterminedVerticalVisibilityVoice, value);
            _changeTracker.TrackChange(nameof(UndeterminedVerticalVisibilityVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the "automatic CB detection" text ATIS value.
    /// </summary>
    public string? AutomaticCbDetectionText
    {
        get
        {
            return _automaticCbDetectionText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _automaticCbDetectionText, value);
            _changeTracker.TrackChange(nameof(AutomaticCbDetectionText), value);
        }
    }

    /// <summary>
    /// Gets or sets the "automatic CB detection" voice ATIS value.
    /// </summary>
    public string? AutomaticCbDetectionVoice
    {
        get
        {
            return _automaticCbDetectionVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _automaticCbDetectionVoice, value);
            _changeTracker.TrackChange(nameof(AutomaticCbDetectionVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether cloud height altitude is in hundreds.
    /// </summary>
    public bool CloudHeightAltitudeInHundreds
    {
        get
        {
            return _cloudHeightAltitudeInHundreds;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _cloudHeightAltitudeInHundreds, value);
            _changeTracker.TrackChange(nameof(CloudHeightAltitudeInHundreds), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to use plus prefix for temperature.
    /// </summary>
    public bool TemperatureUsePlusPrefix
    {
        get
        {
            return _temperatureUsePlusPrefix;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _temperatureUsePlusPrefix, value);
            _changeTracker.TrackChange(nameof(TemperatureUsePlusPrefix), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to speak leading zero for temperature.
    /// </summary>
    public bool TemperatureSpeakLeadingZero
    {
        get
        {
            return _temperatureSpeakLeadingZero;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _temperatureSpeakLeadingZero, value);
            _changeTracker.TrackChange(nameof(TemperatureSpeakLeadingZero), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to use plus prefix for dewpoint.
    /// </summary>
    public bool DewpointUsePlusPrefix
    {
        get
        {
            return _dewpointUsePlusPrefix;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _dewpointUsePlusPrefix, value);
            _changeTracker.TrackChange(nameof(DewpointUsePlusPrefix), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to speak leading zero for dewpoint.
    /// </summary>
    public bool DewpointSpeakLeadingZero
    {
        get
        {
            return _dewpointSpeakLeadingZero;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _dewpointSpeakLeadingZero, value);
            _changeTracker.TrackChange(nameof(DewpointSpeakLeadingZero), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to speak decimal for altimeter.
    /// </summary>
    public bool AltimeterSpeakDecimal
    {
        get
        {
            return _altimeterSpeakDecimal;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _altimeterSpeakDecimal, value);
            _changeTracker.TrackChange(nameof(AltimeterSpeakDecimal), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to auto-include closing statement.
    /// </summary>
    public bool ClosingStatementAutoIncludeClosingStatement
    {
        get
        {
            return _closingStatementAutoIncludeClosingStatement;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _closingStatementAutoIncludeClosingStatement, value);
            _changeTracker.TrackChange(nameof(ClosingStatementAutoIncludeClosingStatement), value);
        }
    }

    /// <summary>
    /// Gets or sets the NOSIG text value.
    /// </summary>
    public string? NosigTextValue
    {
        get
        {
            return _nosigTextValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _nosigTextValue, value);
            _changeTracker.TrackChange(nameof(NosigTextValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the NOSIG voice value.
    /// </summary>
    public string? NosigVoiceValue
    {
        get
        {
            return _nosigVoiceValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _nosigVoiceValue, value);
            _changeTracker.TrackChange(nameof(NosigVoiceValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the BECMG text value.
    /// </summary>
    public string? BecomingTextValue
    {
        get
        {
            return _becomingTextValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _becomingTextValue, value);
            _changeTracker.TrackChange(nameof(BecomingTextValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the BECMG voice value.
    /// </summary>
    public string? BecomingVoiceValue
    {
        get
        {
            return _becomingVoiceValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _becomingVoiceValue, value);
            _changeTracker.TrackChange(nameof(BecomingVoiceValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the TEMPO text value.
    /// </summary>
    public string? TemporaryTextValue
    {
        get
        {
            return _temporaryTextValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _temporaryTextValue, value);
            _changeTracker.TrackChange(nameof(TemporaryTextValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the TEMPO voice value.
    /// </summary>
    public string? TemporaryVoiceValue
    {
        get
        {
            return _temporaryVoiceValue;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _temporaryVoiceValue, value);
            _changeTracker.TrackChange(nameof(TemporaryVoiceValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the trend section.
    /// </summary>
    public string? TrendTemplateText
    {
        get
        {
            return _trendTemplateText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendTemplateText, value);
            _changeTracker.TrackChange(nameof(TrendTemplateText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the trend section.
    /// </summary>
    public string? TrendTemplateVoice
    {
        get
        {
            return _trendTemplateVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendTemplateVoice, value);
            _changeTracker.TrackChange(nameof(TrendTemplateVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text value when TREND is not available.
    /// </summary>
    public string? TrendNotAvailableTextValue
    {
        get
        {
            return _trendNotAvailableText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendNotAvailableText, value);
            _changeTracker.TrackChange(nameof(TrendNotAvailableTextValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice value when TREND is not available.
    /// </summary>
    public string? TrendNotAvailableVoiceValue
    {
        get
        {
            return _trendNotAvailableVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendNotAvailableVoice, value);
            _changeTracker.TrackChange(nameof(TrendNotAvailableVoiceValue), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the standard wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindStandardText
    {
        get
        {
            return _trendWindStandardText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindStandardText, value);
            _changeTracker.TrackChange(nameof(TrendWindStandardText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the standard wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindStandardVoice
    {
        get
        {
            return _trendWindStandardVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindStandardVoice, value);
            _changeTracker.TrackChange(nameof(TrendWindStandardVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the gust wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindStandardGustText
    {
        get
        {
            return _trendWindStandardGustText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindStandardGustText, value);
            _changeTracker.TrackChange(nameof(TrendWindStandardGustText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the gust wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindStandardGustVoice
    {
        get
        {
            return _trendWindStandardGustVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindStandardGustVoice, value);
            _changeTracker.TrackChange(nameof(TrendWindStandardGustVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the variable wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindVariableText
    {
        get
        {
            return _trendWindVariableText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindVariableText, value);
            _changeTracker.TrackChange(nameof(TrendWindVariableText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the variable wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindVariableVoice
    {
        get
        {
            return _trendWindVariableVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindVariableVoice, value);
            _changeTracker.TrackChange(nameof(TrendWindVariableVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the variable gust wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindVariableGustText
    {
        get
        {
            return _trendWindVariableGustText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindVariableGustText, value);
            _changeTracker.TrackChange(nameof(TrendWindVariableGustText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the variable gust wind in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendWindVariableGustVoice
    {
        get
        {
            return _trendWindVariableGustVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendWindVariableGustVoice, value);
            _changeTracker.TrackChange(nameof(TrendWindVariableGustVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the visibility in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendVisibilityTextTemplate
    {
        get
        {
            return _trendVisibilityTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendVisibilityTextTemplate, value);
            _changeTracker.TrackChange(nameof(TrendVisibilityTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the visibility in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendVisibilityVoiceTemplate
    {
        get
        {
            return _trendVisibilityVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendVisibilityVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(TrendVisibilityVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the CAVOK text value in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendCavokText
    {
        get
        {
            return _trendCavokText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendCavokText, value);
            _changeTracker.TrackChange(nameof(TrendCavokText), value);
        }
    }

    /// <summary>
    /// Gets or sets the CAVOK voice value in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendCavokVoice
    {
        get
        {
            return _trendCavokVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendCavokVoice, value);
            _changeTracker.TrackChange(nameof(TrendCavokVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the editable present weather types used in TEMPO and BECMG groups.
    /// </summary>
    public ObservableCollection<PresentWeatherMeta>? TrendPresentWeatherTypes
    {
        get => _trendPresentWeatherTypes;
        set => this.RaiseAndSetIfChanged(ref _trendPresentWeatherTypes, value);
    }

    /// <summary>
    /// Gets or sets the editable cloud types used in TEMPO and BECMG groups.
    /// </summary>
    public ObservableCollection<CloudTypeMeta>? TrendCloudTypes
    {
        get => _trendCloudTypes;
        set => this.RaiseAndSetIfChanged(ref _trendCloudTypes, value);
    }

    /// <summary>
    /// Gets or sets the text template for the cloud layers in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendCloudsTextTemplate
    {
        get
        {
            return _trendCloudsTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendCloudsTextTemplate, value);
            _changeTracker.TrackChange(nameof(TrendCloudsTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the cloud layers in TEMPO and BECMG groups.
    /// </summary>
    public string? TrendCloudsVoiceTemplate
    {
        get
        {
            return _trendCloudsVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _trendCloudsVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(TrendCloudsVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the separator placed between cloud layers in the text ATIS of TEMPO and BECMG groups.
    /// </summary>
    public string TrendCloudsTextLayerSeparator
    {
        get => _trendCloudsTextLayerSeparator;
        set
        {
            this.RaiseAndSetIfChanged(ref _trendCloudsTextLayerSeparator, value);
            _changeTracker.TrackChange(nameof(TrendCloudsTextLayerSeparator), value);
        }
    }

    /// <summary>
    /// Gets or sets the drop-down choice describing the text layer separator of TEMPO and BECMG groups.
    /// </summary>
    public string TrendCloudsTextLayerSeparatorOption
    {
        get => _trendCloudsTextLayerSeparatorOption;
        set
        {
            this.RaiseAndSetIfChanged(ref _trendCloudsTextLayerSeparatorOption, value);

            var separator = SeparatorForOption(value, " ", TrendCloudsTextLayerSeparatorCustom);
            if (separator != null)
            {
                TrendCloudsTextLayerSeparator = separator;
            }
        }
    }

    /// <summary>
    /// Gets or sets the free-text text layer separator shown when the choice is Custom.
    /// </summary>
    public string TrendCloudsTextLayerSeparatorCustom
    {
        get => _trendCloudsTextLayerSeparatorCustom;
        set
        {
            this.RaiseAndSetIfChanged(ref _trendCloudsTextLayerSeparatorCustom, value);

            if (TrendCloudsTextLayerSeparatorOption == "Custom")
            {
                TrendCloudsTextLayerSeparator = value;
            }
        }
    }

    /// <summary>
    /// Gets or sets the editable runway condition wording terms.
    /// </summary>
    public ObservableCollection<RunwayConditionTermMeta>? RunwayConditionTerms
    {
        get => _runwayConditionTerms;
        set => this.RaiseAndSetIfChanged(ref _runwayConditionTerms, value);
    }

    /// <summary>
    /// Gets or sets the text template for the runway condition.
    /// </summary>
    public string? RunwayConditionText
    {
        get
        {
            return _runwayConditionText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _runwayConditionText, value);
            _changeTracker.TrackChange(nameof(RunwayConditionText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the runway condition.
    /// </summary>
    public string? RunwayConditionVoice
    {
        get
        {
            return _runwayConditionVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _runwayConditionVoice, value);
            _changeTracker.TrackChange(nameof(RunwayConditionVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the remark wind.
    /// </summary>
    public string? RemarkWindText
    {
        get
        {
            return _remarkWindText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _remarkWindText, value);
            _changeTracker.TrackChange(nameof(RemarkWindText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the remark wind.
    /// </summary>
    public string? RemarkWindVoice
    {
        get
        {
            return _remarkWindVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _remarkWindVoice, value);
            _changeTracker.TrackChange(nameof(RemarkWindVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the density altitude.
    /// </summary>
    public string? DensityAltitudeText
    {
        get
        {
            return _densityAltitudeText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _densityAltitudeText, value);
            _changeTracker.TrackChange(nameof(DensityAltitudeText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the density altitude.
    /// </summary>
    public string? DensityAltitudeVoice
    {
        get
        {
            return _densityAltitudeVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _densityAltitudeVoice, value);
            _changeTracker.TrackChange(nameof(DensityAltitudeVoice), value);
        }
    }

    /// <summary>
    /// Gets the number styles available for the density altitude.
    /// </summary>
    public IReadOnlyList<string> DensityAltitudeStyles { get; } = [nameof(NumberStyle.Default), nameof(NumberStyle.Group)];

    /// <summary>
    /// Gets or sets the number style of the density altitude in the text ATIS.
    /// </summary>
    public string DensityAltitudeTextStyle
    {
        get
        {
            return _densityAltitudeTextStyle;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _densityAltitudeTextStyle, value);
            _changeTracker.TrackChange(nameof(DensityAltitudeTextStyle), value);
        }
    }

    /// <summary>
    /// Gets or sets the suffix added after the density altitude in the text ATIS.
    /// </summary>
    public string? DensityAltitudeTextSuffix
    {
        get
        {
            return _densityAltitudeTextSuffix;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _densityAltitudeTextSuffix, value);
            _changeTracker.TrackChange(nameof(DensityAltitudeTextSuffix), value);
        }
    }

    /// <summary>
    /// Gets or sets the number style of the density altitude in the voice ATIS.
    /// </summary>
    public string DensityAltitudeVoiceStyle
    {
        get
        {
            return _densityAltitudeVoiceStyle;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _densityAltitudeVoiceStyle, value);
            _changeTracker.TrackChange(nameof(DensityAltitudeVoiceStyle), value);
        }
    }

    /// <summary>
    /// Gets or sets the suffix added after the density altitude in the voice ATIS.
    /// </summary>
    public string? DensityAltitudeVoiceSuffix
    {
        get
        {
            return _densityAltitudeVoiceSuffix;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _densityAltitudeVoiceSuffix, value);
            _changeTracker.TrackChange(nameof(DensityAltitudeVoiceSuffix), value);
        }
    }

    /// <summary>
    /// Gets or sets the text template for the automatic observation.
    /// </summary>
    public string? AutoObservationText
    {
        get
        {
            return _autoObservationText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _autoObservationText, value);
            _changeTracker.TrackChange(nameof(AutoObservationText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice template for the automatic observation.
    /// </summary>
    public string? AutoObservationVoice
    {
        get
        {
            return _autoObservationVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _autoObservationVoice, value);
            _changeTracker.TrackChange(nameof(AutoObservationVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text value for individual runway wind shear.
    /// </summary>
    public string? RunwayWindShearText
    {
        get
        {
            return _runwayWindShearText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _runwayWindShearText, value);
            _changeTracker.TrackChange(nameof(RunwayWindShearText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice value for individual runway wind shear.
    /// </summary>
    public string? RunwayWindShearVoice
    {
        get
        {
            return _runwayWindShearVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _runwayWindShearVoice, value);
            _changeTracker.TrackChange(nameof(RunwayWindShearVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the text value for all runway wind shear.
    /// </summary>
    public string? AllRunwayWindShearText
    {
        get
        {
            return _allRunwayWindShearText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _allRunwayWindShearText, value);
            _changeTracker.TrackChange(nameof(AllRunwayWindShearText), value);
        }
    }

    /// <summary>
    /// Gets or sets the voice value for all runway wind shear.
    /// </summary>
    public string? AllRunwayWindShearVoice
    {
        get
        {
            return _allRunwayWindShearVoice;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _allRunwayWindShearVoice, value);
            _changeTracker.TrackChange(nameof(AllRunwayWindShearVoice), value);
        }
    }

    /// <summary>
    /// Gets or sets the transition levels.
    /// </summary>
    public ObservableCollection<TransitionLevelMeta>? TransitionLevels
    {
        get => _transitionLevelMetas;
        set => this.RaiseAndSetIfChanged(ref _transitionLevelMetas, value);
    }

    /// <summary>
    /// Gets or sets the airports whose QNH is also checked when selecting the transition level.
    /// </summary>
    public string? TransitionLevelAirports
    {
        get
        {
            return _transitionLevelAirports;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _transitionLevelAirports, value);
            _changeTracker.TrackChange(nameof(TransitionLevelAirports), string.Join(" ", ParseIcaos(value)));
        }
    }

    /// <summary>
    /// Gets or sets the transition level text template.
    /// </summary>
    public string? TransitionLevelTextTemplate
    {
        get
        {
            return _transitionLevelTextTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _transitionLevelTextTemplate, value);
            _changeTracker.TrackChange(nameof(TransitionLevelTextTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the transition level voice template.
    /// </summary>
    public string? TransitionLevelVoiceTemplate
    {
        get
        {
            return _transitionLevelVoiceTemplate;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _transitionLevelVoiceTemplate, value);
            _changeTracker.TrackChange(nameof(TransitionLevelVoiceTemplate), value);
        }
    }

    /// <summary>
    /// Gets or sets the present weather types.
    /// </summary>
    public ObservableCollection<PresentWeatherMeta>? PresentWeatherTypes
    {
        get => _presentWeatherTypes;
        set => this.RaiseAndSetIfChanged(ref _presentWeatherTypes, value);
    }

    /// <summary>
    /// Gets or sets the filtered present weather types.
    /// </summary>
    public ObservableCollection<PresentWeatherMeta>? FilteredPresentWeatherTypes
    {
        get => _filteredPresentWeatherTypes;
        set => this.RaiseAndSetIfChanged(ref _filteredPresentWeatherTypes, value);
    }

    /// <summary>
    /// Gets or sets the search term for filtering present weather types.
    /// </summary>
    public string PresentWeatherSearchTerm
    {
        get
        {
            return _presentWeatherSearchTerm;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _presentWeatherSearchTerm, value);
            FilterPresentWeatherTypes();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to filter present weather types by acronym.
    /// </summary>
    public bool PresentWeatherFilterAcronym
    {
        get
        {
            return _presentWeatherFilterAcronym;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _presentWeatherFilterAcronym, value);
            FilterPresentWeatherTypes();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to filter present weather types by text value.
    /// </summary>
    public bool PresentWeatherFilterText
    {
        get
        {
            return _presentWeatherFilterText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _presentWeatherFilterText, value);
            FilterPresentWeatherTypes();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to filter present weather types by spoken value.
    /// </summary>
    public bool PresentWeatherFilterSpoken
    {
        get
        {
            return _presentWeatherFilterSpoken;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _presentWeatherFilterSpoken, value);
            FilterPresentWeatherTypes();
        }
    }

    /// <summary>
    /// Gets or sets the cloud types.
    /// </summary>
    public ObservableCollection<CloudTypeMeta>? CloudTypes
    {
        get => _cloudTypes;
        set => this.RaiseAndSetIfChanged(ref _cloudTypes, value);
    }

    /// <summary>
    /// Gets or sets the convective cloud types.
    /// </summary>
    public ObservableCollection<ConvectiveCloudTypeMeta>? ConvectiveCloudTypes
    {
        get => _convectiveCloudTypes;
        set => this.RaiseAndSetIfChanged(ref _convectiveCloudTypes, value);
    }

    /// <summary>
    /// Gets or sets the text and voice ATIS output for the compass directions of a directional visibility.
    /// </summary>
    public ObservableCollection<VisibilityDirectionMeta>? VisibilityDirections
    {
        get => _visibilityDirections;
        set => this.RaiseAndSetIfChanged(ref _visibilityDirections, value);
    }

    /// <summary>
    /// Gets or sets the rules describing how a metric visibility is written in the text ATIS.
    /// </summary>
    public ObservableCollection<VisibilityFormatRule>? VisibilityFormatRules
    {
        get => _visibilityTextRules;
        set => this.RaiseAndSetIfChanged(ref _visibilityTextRules, value);
    }

    /// <summary>
    /// Gets the sample visibilities formatted with the current <see cref="VisibilityFormatRules"/>.
    /// </summary>
    public IReadOnlyList<VisibilityFormatPreview> VisibilityFormatRulesPreview
    {
        get => _visibilityFormatRulesPreview;
        private set => this.RaiseAndSetIfChanged(ref _visibilityFormatRulesPreview, value);
    }

    /// <summary>
    /// Gets or sets the text ATIS output for RVR tendencies.
    /// </summary>
    public ObservableCollection<TextOverrideMeta>? RvrTendencyTexts
    {
        get => _rvrTendencyTexts;
        set => this.RaiseAndSetIfChanged(ref _rvrTendencyTexts, value);
    }

    /// <summary>
    /// Gets or sets the spoken fractional visibility values.
    /// </summary>
    public ObservableCollection<TextOverrideMeta>? VisibilityFractionVoice
    {
        get => _visibilityFractionVoice;
        set => this.RaiseAndSetIfChanged(ref _visibilityFractionVoice, value);
    }

    /// <summary>
    /// Gets or sets the spoken runway visual range phrases.
    /// </summary>
    public ObservableCollection<TextOverrideMeta>? RvrVoicePhrases
    {
        get => _rvrVoicePhrases;
        set => this.RaiseAndSetIfChanged(ref _rvrVoicePhrases, value);
    }

    /// <summary>
    /// Gets or sets the cloud altitude variable format options.
    /// </summary>
    public ObservableCollection<VariableFormatMeta>? CloudAltitudeFormats
    {
        get => _cloudAltitudeFormats;
        set => this.RaiseAndSetIfChanged(ref _cloudAltitudeFormats, value);
    }

    /// <summary>
    /// Gets or sets the wind variable format options.
    /// </summary>
    public ObservableCollection<VariableFormatMeta>? WindVariableFormats
    {
        get => _windVariableFormats;
        set => this.RaiseAndSetIfChanged(ref _windVariableFormats, value);
    }

    /// <summary>
    /// Gets or sets the altimeter variable format options.
    /// </summary>
    public ObservableCollection<VariableFormatMeta>? AltimeterVariableFormats
    {
        get => _altimeterVariableFormats;
        set => this.RaiseAndSetIfChanged(ref _altimeterVariableFormats, value);
    }

    /// <summary>
    /// Gets or sets the temperature variable format options.
    /// </summary>
    public ObservableCollection<VariableFormatMeta>? TemperatureVariableFormats
    {
        get => _temperatureVariableFormats;
        set => this.RaiseAndSetIfChanged(ref _temperatureVariableFormats, value);
    }

    /// <summary>
    /// Gets or sets the dewpoint variable format options.
    /// </summary>
    public ObservableCollection<VariableFormatMeta>? DewpointVariableFormats
    {
        get => _dewpointVariableFormats;
        set => this.RaiseAndSetIfChanged(ref _dewpointVariableFormats, value);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposables.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Applies pending, unsaved changes.</summary>
    /// <param name="hasErrors">A value indicating whether there are errors.</param>
    /// <returns>A value indicating whether changes are applied.</returns>
    public bool ApplyChanges(out bool hasErrors)
    {
        if (SelectedStation == null)
        {
            hasErrors = false;
            return false;
        }

        ClearAllErrors();

        if (!string.IsNullOrEmpty(RoutineObservationTime))
        {
            var observationTimes = new List<int>();
            foreach (var interval in RoutineObservationTime.Split(','))
            {
                if (int.TryParse(interval, out var value))
                {
                    if (value < 0 || value > 59)
                    {
                        RaiseError(nameof(RoutineObservationTime),
                            "Invalid routine observation time. Time values must between 0 and 59.");
                        hasErrors = true;
                        return false;
                    }

                    if (observationTimes.Contains(value))
                    {
                        RaiseError(nameof(RoutineObservationTime), "Duplicate routine observation time values.");
                        hasErrors = true;
                        return false;
                    }

                    observationTimes.Add(value);
                }
            }

            SelectedStation.AtisFormat.ObservationTime.StandardUpdateTime = observationTimes;
        }
        else
        {
            SelectedStation.AtisFormat.ObservationTime.StandardUpdateTime = null;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.SpeakLeadingZero != SpeakWindSpeedLeadingZero)
        {
            SelectedStation.AtisFormat.SurfaceWind.SpeakLeadingZero = SpeakWindSpeedLeadingZero;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.SpeakWindSpeedGroupFormat != SpeakWindSpeedGroupFormat)
        {
            SelectedStation.AtisFormat.SurfaceWind.SpeakWindSpeedGroupFormat = SpeakWindSpeedGroupFormat;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.MagneticVariation.Enabled != MagneticVariationEnabled)
        {
            SelectedStation.AtisFormat.SurfaceWind.MagneticVariation.Enabled = MagneticVariationEnabled;
        }

        if (int.TryParse(MagneticVariationValue, out var magneticVariation))
        {
            if (SelectedStation.AtisFormat.SurfaceWind.MagneticVariation.MagneticDegrees != magneticVariation)
            {
                SelectedStation.AtisFormat.SurfaceWind.MagneticVariation.MagneticDegrees = magneticVariation;
            }
        }
        else
        {
            SelectedStation.AtisFormat.SurfaceWind.MagneticVariation.Enabled = false;
            SelectedStation.AtisFormat.SurfaceWind.MagneticVariation.MagneticDegrees = 0;
        }

        if (SelectedStation.AtisFormat.ObservationTime.Template.Text != ObservationTimeTextTemplate)
        {
            SelectedStation.AtisFormat.ObservationTime.Template.Text = ObservationTimeTextTemplate;
        }

        if (SelectedStation.AtisFormat.ObservationTime.Template.Voice != ObservationTimeVoiceTemplate)
        {
            SelectedStation.AtisFormat.ObservationTime.Template.Voice = ObservationTimeVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.AtisTime.Template.Text != AtisTimeTextTemplate)
        {
            SelectedStation.AtisFormat.AtisTime.Template.Text = AtisTimeTextTemplate;
        }

        if (SelectedStation.AtisFormat.AtisTime.Template.Voice != AtisTimeVoiceTemplate)
        {
            SelectedStation.AtisFormat.AtisTime.Template.Voice = AtisTimeVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.Standard.Template.Text != StandardWindTextTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.Standard.Template.Text = StandardWindTextTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.Standard.Template.Voice != StandardWindVoiceTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.Standard.Template.Voice = StandardWindVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.StandardGust.Template.Text != StandardGustWindTextTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.StandardGust.Template.Text = StandardGustWindTextTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.StandardGust.Template.Voice !=
            StandardGustWindVoiceTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.StandardGust.Template.Voice =
                StandardGustWindVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.Variable.Template.Text != VariableWindTextTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.Variable.Template.Text = VariableWindTextTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.Variable.Template.Voice != VariableWindVoiceTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.Variable.Template.Voice = VariableWindVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.VariableGust.Template.Text != VariableGustWindTextTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.VariableGust.Template.Text = VariableGustWindTextTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.VariableGust.Template.Voice !=
            VariableGustWindVoiceTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.VariableGust.Template.Voice =
                VariableGustWindVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.VariableDirection.Template.Text !=
            VariableDirectionWindTextTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.VariableDirection.Template.Text =
                VariableDirectionWindTextTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.VariableDirection.Template.Voice !=
            VariableDirectionWindVoiceTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.VariableDirection.Template.Voice =
                VariableDirectionWindVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.Calm.Template.Text != CalmWindTextTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.Calm.Template.Text = CalmWindTextTemplate;
        }

        if (SelectedStation.AtisFormat.SurfaceWind.Calm.Template.Voice != CalmWindVoiceTemplate)
        {
            SelectedStation.AtisFormat.SurfaceWind.Calm.Template.Voice = CalmWindVoiceTemplate;
        }

        if (int.TryParse(CalmWindSpeed, out var speed))
        {
            if (SelectedStation.AtisFormat.SurfaceWind.Calm.CalmWindSpeed != speed)
            {
                SelectedStation.AtisFormat.SurfaceWind.Calm.CalmWindSpeed = speed;
            }
        }

        if (SelectedStation.AtisFormat.Visibility.Template.Text != VisibilityTextTemplate)
        {
            SelectedStation.AtisFormat.Visibility.Template.Text = VisibilityTextTemplate;
        }

        if (SelectedStation.AtisFormat.Visibility.Template.Voice != VisibilityVoiceTemplate)
        {
            SelectedStation.AtisFormat.Visibility.Template.Voice = VisibilityVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.PresentWeather.Template.Text != PresentWeatherTextTemplate)
        {
            SelectedStation.AtisFormat.PresentWeather.Template.Text = PresentWeatherTextTemplate;
        }

        if (SelectedStation.AtisFormat.PresentWeather.Template.Voice != PresentWeatherVoiceTemplate)
        {
            SelectedStation.AtisFormat.PresentWeather.Template.Voice = PresentWeatherVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.RecentWeather.Template.Text != RecentWeatherTextTemplate)
        {
            SelectedStation.AtisFormat.RecentWeather.Template.Text = RecentWeatherTextTemplate;
        }

        if (SelectedStation.AtisFormat.RecentWeather.Template.Voice != RecentWeatherVoiceTemplate)
        {
            SelectedStation.AtisFormat.RecentWeather.Template.Voice = RecentWeatherVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.Clouds.Template.Text != CloudsTextTemplate)
        {
            SelectedStation.AtisFormat.Clouds.Template.Text = CloudsTextTemplate;
        }

        if (SelectedStation.AtisFormat.Clouds.Template.Voice != CloudsVoiceTemplate)
        {
            SelectedStation.AtisFormat.Clouds.Template.Voice = CloudsVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.Clouds.TextLayerSeparator != CloudsTextLayerSeparator)
        {
            SelectedStation.AtisFormat.Clouds.TextLayerSeparator = CloudsTextLayerSeparator;
        }

        if (SelectedStation.AtisFormat.Temperature.Template.Text != TemperatureTextTemplate)
        {
            SelectedStation.AtisFormat.Temperature.Template.Text = TemperatureTextTemplate;
        }

        if (SelectedStation.AtisFormat.Temperature.Template.Voice != TemperatureVoiceTemplate)
        {
            SelectedStation.AtisFormat.Temperature.Template.Voice = TemperatureVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.Dewpoint.Template.Text != DewpointTextTemplate)
        {
            SelectedStation.AtisFormat.Dewpoint.Template.Text = DewpointTextTemplate;
        }

        if (SelectedStation.AtisFormat.Dewpoint.Template.Voice != DewpointVoiceTemplate)
        {
            SelectedStation.AtisFormat.Dewpoint.Template.Voice = DewpointVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.Altimeter.Template.Text != AltimeterTextTemplate)
        {
            SelectedStation.AtisFormat.Altimeter.Template.Text = AltimeterTextTemplate;
        }

        if (SelectedStation.AtisFormat.Altimeter.Template.Voice != AltimeterVoiceTemplate)
        {
            SelectedStation.AtisFormat.Altimeter.Template.Voice = AltimeterVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.ClosingStatement.Template.Text != ClosingStatementTextTemplate)
        {
            SelectedStation.AtisFormat.ClosingStatement.Template.Text = ClosingStatementTextTemplate;
        }

        if (SelectedStation.AtisFormat.ClosingStatement.Template.Voice != ClosingStatementVoiceTemplate)
        {
            SelectedStation.AtisFormat.ClosingStatement.Template.Voice = ClosingStatementVoiceTemplate;
        }

        if (VisibilityFractionVoice != null)
        {
            var fractions = VisibilityFractionVoice.ToDictionary(x => x.Key, x => x.Text);
            if (!SelectedStation.AtisFormat.Visibility.FractionVoice.SequenceEqual(fractions))
            {
                SelectedStation.AtisFormat.Visibility.FractionVoice = fractions;
            }
        }

        if (RvrVoicePhrases != null)
        {
            var phrases = RvrVoicePhrases.ToDictionary(x => x.Key, x => x.Text);
            if (!SelectedStation.AtisFormat.RunwayVisualRange.VoicePhrases.SequenceEqual(phrases))
            {
                SelectedStation.AtisFormat.RunwayVisualRange.VoicePhrases = phrases;
            }
        }

        if (CloudAltitudeFormats is { Count: > 0 })
        {
            var altitude = ToFormat(CloudAltitudeFormats[0]);
            if (!FormatsEqual(SelectedStation.AtisFormat.Clouds.AltitudeFormat, altitude))
            {
                SelectedStation.AtisFormat.Clouds.AltitudeFormat = altitude;
            }
        }

        if (SelectedStation.AtisFormat.Visibility.CavokVoice != VisibilityCavokVoice)
        {
            SelectedStation.AtisFormat.Visibility.CavokVoice = VisibilityCavokVoice ?? string.Empty;
        }

        if (SelectedStation.AtisFormat.Visibility.CavokText != VisibilityCavokText)
        {
            SelectedStation.AtisFormat.Visibility.CavokText = VisibilityCavokText ?? string.Empty;
        }

        if (SelectedStation.AtisFormat.RunwayVisualRange.SpokenText != RvrSpokenText)
        {
            SelectedStation.AtisFormat.RunwayVisualRange.SpokenText = RvrSpokenText;
        }

        if (SelectedStation.AtisFormat.RunwayVisualRange.Template.Text != RvrTextTemplate)
        {
            SelectedStation.AtisFormat.RunwayVisualRange.Template.Text = RvrTextTemplate;
        }

        if (SelectedStation.AtisFormat.RunwayVisualRange.Template.Voice != RvrVoiceTemplate)
        {
            SelectedStation.AtisFormat.RunwayVisualRange.Template.Voice = RvrVoiceTemplate;
        }

        if (SelectedStation.AtisFormat.RunwayVisualRange.NeutralTendency != RvrTendencyNeutralText)
        {
            SelectedStation.AtisFormat.RunwayVisualRange.NeutralTendency = RvrTendencyNeutralText;
        }

        if (SelectedStation.AtisFormat.RunwayVisualRange.GoingUpTendency != RvrTendencyGoingUpText)
        {
            SelectedStation.AtisFormat.RunwayVisualRange.GoingUpTendency = RvrTendencyGoingUpText;
        }

        if (SelectedStation.AtisFormat.RunwayVisualRange.GoingDownTendency != RvrTendencyGoingDownText)
        {
            SelectedStation.AtisFormat.RunwayVisualRange.GoingDownTendency = RvrTendencyGoingDownText;
        }

        if (PresentWeatherTypes != null && SelectedStation.AtisFormat.PresentWeather.PresentWeatherTypes !=
            PresentWeatherTypes.ToDictionary(
                x => x.Key,
                x => new PresentWeather.WeatherDescriptorType(x.Text, x.Spoken)))
        {
            SelectedStation.AtisFormat.PresentWeather.PresentWeatherTypes = PresentWeatherTypes.ToDictionary(
                x => x.Key,
                x => new PresentWeather.WeatherDescriptorType(x.Text, x.Spoken));
        }

        if (SelectedCeilingLayers != null &&
            !SelectedStation.AtisFormat.Clouds.CloudCeilingLayerTypes.SequenceEqual(SelectedCeilingLayers))
        {
            SelectedStation.AtisFormat.Clouds.CloudCeilingLayerTypes.Clear();
            SelectedStation.AtisFormat.Clouds.CloudCeilingLayerTypes.AddRange(SelectedCeilingLayers);
        }

        if (SelectedStation.AtisFormat.Clouds.IdentifyCeilingLayer != CloudsIdentifyCeilingLayer)
        {
            SelectedStation.AtisFormat.Clouds.IdentifyCeilingLayer = CloudsIdentifyCeilingLayer;
        }

        if (SelectedStation.AtisFormat.Clouds.IdentifyCeilingLayerTextAtis != CloudsIdentifyCeilingLayerTextAtis)
        {
            SelectedStation.AtisFormat.Clouds.IdentifyCeilingLayerTextAtis = CloudsIdentifyCeilingLayerTextAtis;
        }

        if (SelectedStation.AtisFormat.Clouds.TextAtisCeilingPrefix != CloudCeilingLayerPrefixTextAtis)
        {
            SelectedStation.AtisFormat.Clouds.TextAtisCeilingPrefix = CloudCeilingLayerPrefixTextAtis;
        }

        if (SelectedStation.AtisFormat.Clouds.ConvertToMetric != CloudsConvertToMetric)
        {
            SelectedStation.AtisFormat.Clouds.ConvertToMetric = CloudsConvertToMetric;
        }

        if (SelectedStation.AtisFormat.Clouds.IsAltitudeInHundreds != CloudHeightAltitudeInHundreds)
        {
            SelectedStation.AtisFormat.Clouds.IsAltitudeInHundreds = CloudHeightAltitudeInHundreds;
        }

        if (SelectedStation.AtisFormat.Clouds.UndeterminedLayerAltitude.Text != UndeterminedLayerAltitudeText)
        {
            SelectedStation.AtisFormat.Clouds.UndeterminedLayerAltitude.Text =
                UndeterminedLayerAltitudeText ?? string.Empty;
        }

        if (SelectedStation.AtisFormat.Clouds.UndeterminedLayerAltitude.Voice !=
            UndeterminedLayerAltitudeVoice)
        {
            SelectedStation.AtisFormat.Clouds.UndeterminedLayerAltitude.Voice =
                UndeterminedLayerAltitudeVoice ?? string.Empty;
        }

        if (SelectedStation.AtisFormat.Clouds.UndeterminedVerticalVisibility.Text !=
            UndeterminedVerticalVisibilityText)
        {
            SelectedStation.AtisFormat.Clouds.UndeterminedVerticalVisibility.Text =
                UndeterminedVerticalVisibilityText ?? string.Empty;
        }

        if (SelectedStation.AtisFormat.Clouds.UndeterminedVerticalVisibility.Voice !=
            UndeterminedVerticalVisibilityVoice)
        {
            SelectedStation.AtisFormat.Clouds.UndeterminedVerticalVisibility.Voice =
                UndeterminedVerticalVisibilityVoice ?? string.Empty;
        }

        if (SelectedStation.AtisFormat.Clouds.AutomaticCbDetection.Text != AutomaticCbDetectionText)
        {
            SelectedStation.AtisFormat.Clouds.AutomaticCbDetection.Text = AutomaticCbDetectionText;
        }

        if (SelectedStation.AtisFormat.Clouds.AutomaticCbDetection.Voice != AutomaticCbDetectionVoice)
        {
            SelectedStation.AtisFormat.Clouds.AutomaticCbDetection.Voice = AutomaticCbDetectionVoice;
        }

        if (CloudTypes != null && SelectedStation.AtisFormat.Clouds.Types != CloudTypes.ToDictionary(
                x => x.Acronym,
                meta => new CloudType(meta.Text, meta.Spoken)))
        {
            SelectedStation.AtisFormat.Clouds.Types = CloudTypes.ToDictionary(
                x => x.Acronym,
                meta => new CloudType(meta.Text, meta.Spoken));
        }

        if (ConvectiveCloudTypes != null && SelectedStation.AtisFormat.Clouds.ConvectiveTypes !=
            ConvectiveCloudTypes.ToDictionary(x => x.Key, x => x.Value))
        {
            SelectedStation.AtisFormat.Clouds.ConvectiveTypes =
                ConvectiveCloudTypes.ToDictionary(x => x.Key, x => x.Value);
        }

        if (ConvectiveCloudTypes != null)
        {
            var convectiveText = ConvectiveCloudTypes.ToDictionary(x => x.Key, x => x.Text);
            if (!SelectedStation.AtisFormat.Clouds.ConvectiveTypesText.SequenceEqual(convectiveText))
            {
                SelectedStation.AtisFormat.Clouds.ConvectiveTypesText = convectiveText;
            }
        }

        if (WindVariableFormats != null)
        {
            foreach (var meta in WindVariableFormats)
            {
                var format = ToFormat(meta);
                if (!SelectedStation.AtisFormat.SurfaceWind.VariableFormats.TryGetValue(meta.Key, out var existing) ||
                    !FormatsEqual(existing, format))
                {
                    SelectedStation.AtisFormat.SurfaceWind.VariableFormats[meta.Key] = format;
                }
            }
        }

        if (AltimeterVariableFormats != null)
        {
            foreach (var meta in AltimeterVariableFormats)
            {
                var format = ToFormat(meta);
                if (!SelectedStation.AtisFormat.Altimeter.VariableFormats.TryGetValue(meta.Key, out var existing) ||
                    !FormatsEqual(existing, format))
                {
                    SelectedStation.AtisFormat.Altimeter.VariableFormats[meta.Key] = format;
                }
            }
        }

        if (TemperatureVariableFormats is { Count: > 0 })
        {
            var format = ToFormat(TemperatureVariableFormats[0]);
            if (!FormatsEqual(SelectedStation.AtisFormat.Temperature.Format, format))
            {
                SelectedStation.AtisFormat.Temperature.Format = format;
            }
        }

        if (DewpointVariableFormats is { Count: > 0 })
        {
            var format = ToFormat(DewpointVariableFormats[0]);
            if (!FormatsEqual(SelectedStation.AtisFormat.Dewpoint.Format, format))
            {
                SelectedStation.AtisFormat.Dewpoint.Format = format;
            }
        }

        if (VisibilityFormatRules != null)
        {
            var rules = VisibilityFormatRules.Select(item => item with { }).ToList();
            if (!SelectedStation.AtisFormat.Visibility.FormatRules.SequenceEqual(rules))
            {
                SelectedStation.AtisFormat.Visibility.FormatRules = rules;
            }
        }

        if (VisibilityDirections != null)
        {
            var directionText = VisibilityDirections.ToDictionary(x => x.Key, x => x.Text);
            if (!SelectedStation.AtisFormat.Visibility.DirectionText.SequenceEqual(directionText))
            {
                SelectedStation.AtisFormat.Visibility.DirectionText = directionText;
            }

            foreach (var direction in VisibilityDirections)
            {
                SelectedStation.AtisFormat.Visibility.SetDirectionVoice(direction.Key, direction.Voice ?? string.Empty);
            }
        }

        if (RvrTendencyTexts != null)
        {
            var tendencyText = RvrTendencyTexts.ToDictionary(x => x.Key, x => x.Text);
            if (!SelectedStation.AtisFormat.RunwayVisualRange.TendencyText.SequenceEqual(tendencyText))
            {
                SelectedStation.AtisFormat.RunwayVisualRange.TendencyText = tendencyText;
            }
        }

        if (SelectedStation.AtisFormat.Temperature.UsePlusPrefix != TemperatureUsePlusPrefix)
        {
            SelectedStation.AtisFormat.Temperature.UsePlusPrefix = TemperatureUsePlusPrefix;
        }

        if (SelectedStation.AtisFormat.Temperature.SpeakLeadingZero != TemperatureSpeakLeadingZero)
        {
            SelectedStation.AtisFormat.Temperature.SpeakLeadingZero = TemperatureSpeakLeadingZero;
        }

        if (SelectedStation.AtisFormat.Dewpoint.UsePlusPrefix != DewpointUsePlusPrefix)
        {
            SelectedStation.AtisFormat.Dewpoint.UsePlusPrefix = DewpointUsePlusPrefix;
        }

        if (SelectedStation.AtisFormat.Dewpoint.SpeakLeadingZero != DewpointSpeakLeadingZero)
        {
            SelectedStation.AtisFormat.Dewpoint.SpeakLeadingZero = DewpointSpeakLeadingZero;
        }

        if (SelectedStation.AtisFormat.Altimeter.PronounceDecimal != AltimeterSpeakDecimal)
        {
            SelectedStation.AtisFormat.Altimeter.PronounceDecimal = AltimeterSpeakDecimal;
        }

        if (SelectedStation.AtisFormat.Trend.NosigText != NosigTextValue)
        {
            SelectedStation.AtisFormat.Trend.NosigText = NosigTextValue;
        }

        if (SelectedStation.AtisFormat.Trend.NosigVoice != NosigVoiceValue)
        {
            SelectedStation.AtisFormat.Trend.NosigVoice = NosigVoiceValue;
        }

        if (SelectedStation.AtisFormat.Trend.BecomingText != BecomingTextValue)
        {
            SelectedStation.AtisFormat.Trend.BecomingText = BecomingTextValue;
        }

        if (SelectedStation.AtisFormat.Trend.BecomingVoice != BecomingVoiceValue)
        {
            SelectedStation.AtisFormat.Trend.BecomingVoice = BecomingVoiceValue;
        }

        if (SelectedStation.AtisFormat.Trend.TemporaryText != TemporaryTextValue)
        {
            SelectedStation.AtisFormat.Trend.TemporaryText = TemporaryTextValue;
        }

        if (SelectedStation.AtisFormat.Trend.TemporaryVoice != TemporaryVoiceValue)
        {
            SelectedStation.AtisFormat.Trend.TemporaryVoice = TemporaryVoiceValue;
        }

        if (SelectedStation.AtisFormat.Trend.TemplateText != TrendTemplateText)
        {
            SelectedStation.AtisFormat.Trend.TemplateText = TrendTemplateText;
        }

        if (SelectedStation.AtisFormat.Trend.TemplateVoice != TrendTemplateVoice)
        {
            SelectedStation.AtisFormat.Trend.TemplateVoice = TrendTemplateVoice;
        }

        if (SelectedStation.AtisFormat.Trend.NotAvailableText != TrendNotAvailableTextValue)
        {
            SelectedStation.AtisFormat.Trend.NotAvailableText = TrendNotAvailableTextValue;
        }

        if (SelectedStation.AtisFormat.Trend.NotAvailableVoice != TrendNotAvailableVoiceValue)
        {
            SelectedStation.AtisFormat.Trend.NotAvailableVoice = TrendNotAvailableVoiceValue;
        }

        var prevailingWind = SelectedStation.AtisFormat.SurfaceWind;
        if (TrendWindStandardText != prevailingWind.Standard.Template.Text ||
            TrendWindStandardVoice != prevailingWind.Standard.Template.Voice ||
            TrendWindStandardGustText != prevailingWind.StandardGust.Template.Text ||
            TrendWindStandardGustVoice != prevailingWind.StandardGust.Template.Voice ||
            TrendWindVariableText != prevailingWind.Variable.Template.Text ||
            TrendWindVariableVoice != prevailingWind.Variable.Template.Voice ||
            TrendWindVariableGustText != prevailingWind.VariableGust.Template.Text ||
            TrendWindVariableGustVoice != prevailingWind.VariableGust.Template.Voice)
        {
            var wind = SelectedStation.AtisFormat.Trend.SurfaceWind ??= CopyFormat(prevailingWind);
            wind.Standard.Template.Text = TrendWindStandardText;
            wind.Standard.Template.Voice = TrendWindStandardVoice;
            wind.StandardGust.Template.Text = TrendWindStandardGustText;
            wind.StandardGust.Template.Voice = TrendWindStandardGustVoice;
            wind.Variable.Template.Text = TrendWindVariableText;
            wind.Variable.Template.Voice = TrendWindVariableVoice;
            wind.VariableGust.Template.Text = TrendWindVariableGustText;
            wind.VariableGust.Template.Voice = TrendWindVariableGustVoice;
        }
        else if (SelectedStation.AtisFormat.Trend.SurfaceWind != null)
        {
            SelectedStation.AtisFormat.Trend.SurfaceWind = null;
        }

        var prevailingVisibility = SelectedStation.AtisFormat.Visibility;
        if (TrendVisibilityTextTemplate != prevailingVisibility.Template.Text ||
            TrendVisibilityVoiceTemplate != prevailingVisibility.Template.Voice ||
            TrendCavokText != prevailingVisibility.CavokText ||
            TrendCavokVoice != prevailingVisibility.CavokVoice)
        {
            var visibility = SelectedStation.AtisFormat.Trend.Visibility ??= CopyFormat(prevailingVisibility);
            visibility.Template.Text = TrendVisibilityTextTemplate;
            visibility.Template.Voice = TrendVisibilityVoiceTemplate;
            visibility.CavokText = TrendCavokText ?? visibility.CavokText;
            visibility.CavokVoice = TrendCavokVoice ?? visibility.CavokVoice;
        }
        else if (SelectedStation.AtisFormat.Trend.Visibility != null)
        {
            SelectedStation.AtisFormat.Trend.Visibility = null;
        }

        var prevailingWeather = SelectedStation.AtisFormat.PresentWeather;
        var trendWeatherTypes = TrendPresentWeatherTypes?.ToDictionary(
            x => x.Key,
            x => new PresentWeather.WeatherDescriptorType(x.Text, x.Spoken));
        if (trendWeatherTypes != null && !WeatherTypesEqual(prevailingWeather.PresentWeatherTypes, trendWeatherTypes))
        {
            var presentWeather = SelectedStation.AtisFormat.Trend.PresentWeather ??= CopyFormat(prevailingWeather);
            presentWeather.PresentWeatherTypes = trendWeatherTypes;
        }
        else if (SelectedStation.AtisFormat.Trend.PresentWeather != null)
        {
            SelectedStation.AtisFormat.Trend.PresentWeather = null;
        }

        var prevailingClouds = SelectedStation.AtisFormat.Clouds;
        var trendCloudTypes = TrendCloudTypes?.ToDictionary(
            x => x.Acronym,
            meta => new CloudType(meta.Text, meta.Spoken));
        if (TrendCloudsTextTemplate != prevailingClouds.Template.Text ||
            TrendCloudsVoiceTemplate != prevailingClouds.Template.Voice ||
            TrendCloudsTextLayerSeparator != prevailingClouds.TextLayerSeparator ||
            (trendCloudTypes != null && !CloudTypesEqual(prevailingClouds.Types, trendCloudTypes)))
        {
            var clouds = SelectedStation.AtisFormat.Trend.Clouds ??= CopyFormat(prevailingClouds);
            clouds.Template.Text = TrendCloudsTextTemplate;
            clouds.Template.Voice = TrendCloudsVoiceTemplate;
            clouds.TextLayerSeparator = TrendCloudsTextLayerSeparator;
            if (trendCloudTypes != null)
            {
                clouds.Types = trendCloudTypes;
            }
        }
        else if (SelectedStation.AtisFormat.Trend.Clouds != null)
        {
            SelectedStation.AtisFormat.Trend.Clouds = null;
        }

        if (SelectedStation.AtisFormat.RunwayCondition.TextTemplate != RunwayConditionText)
        {
            SelectedStation.AtisFormat.RunwayCondition.TextTemplate = RunwayConditionText;
        }

        if (SelectedStation.AtisFormat.RunwayCondition.VoiceTemplate != RunwayConditionVoice)
        {
            SelectedStation.AtisFormat.RunwayCondition.VoiceTemplate = RunwayConditionVoice;
        }

        if (RunwayConditionTerms != null)
        {
            SelectedStation.AtisFormat.RunwayCondition.Terms = RunwayConditionTerms.ToDictionary(
                x => x.Key,
                x => new RunwayConditionTerm(x.Text, x.Spoken));
        }

        if (SelectedStation.AtisFormat.RemarkWind.TextTemplate != RemarkWindText)
        {
            SelectedStation.AtisFormat.RemarkWind.TextTemplate = RemarkWindText;
        }

        if (SelectedStation.AtisFormat.RemarkWind.VoiceTemplate != RemarkWindVoice)
        {
            SelectedStation.AtisFormat.RemarkWind.VoiceTemplate = RemarkWindVoice;
        }

        if (SelectedStation.AtisFormat.DensityAltitude.TextTemplate != DensityAltitudeText)
        {
            SelectedStation.AtisFormat.DensityAltitude.TextTemplate = DensityAltitudeText;
        }

        if (SelectedStation.AtisFormat.DensityAltitude.VoiceTemplate != DensityAltitudeVoice)
        {
            SelectedStation.AtisFormat.DensityAltitude.VoiceTemplate = DensityAltitudeVoice;
        }

        var densityAltitudeFormat = ToFormat(new VariableFormatMeta(
            "altitude", DensityAltitudeTextStyle, DensityAltitudeTextSuffix ?? string.Empty, DensityAltitudeVoiceStyle, DensityAltitudeVoiceSuffix ?? string.Empty));
        if (!FormatsEqual(SelectedStation.AtisFormat.DensityAltitude.Format, densityAltitudeFormat))
        {
            SelectedStation.AtisFormat.DensityAltitude.Format = densityAltitudeFormat;
        }

        if (SelectedStation.AtisFormat.AutoObservation.TextTemplate != AutoObservationText)
        {
            SelectedStation.AtisFormat.AutoObservation.TextTemplate = AutoObservationText;
        }

        if (SelectedStation.AtisFormat.AutoObservation.VoiceTemplate != AutoObservationVoice)
        {
            SelectedStation.AtisFormat.AutoObservation.VoiceTemplate = AutoObservationVoice;
        }

        if (SelectedStation.AtisFormat.WindShear.RunwayText != RunwayWindShearText)
        {
            SelectedStation.AtisFormat.WindShear.RunwayText = RunwayWindShearText;
        }

        if (SelectedStation.AtisFormat.WindShear.RunwayVoice != RunwayWindShearVoice)
        {
            SelectedStation.AtisFormat.WindShear.RunwayVoice = RunwayWindShearVoice;
        }

        if (SelectedStation.AtisFormat.WindShear.AllRunwayText != AllRunwayWindShearText)
        {
            SelectedStation.AtisFormat.WindShear.AllRunwayText = AllRunwayWindShearText;
        }

        if (SelectedStation.AtisFormat.WindShear.AllRunwayVoice != AllRunwayWindShearVoice)
        {
            SelectedStation.AtisFormat.WindShear.AllRunwayVoice = AllRunwayWindShearVoice;
        }

        if (SelectedStation.AtisFormat.ClosingStatement.AutoIncludeClosingStatement !=
            ClosingStatementAutoIncludeClosingStatement)
        {
            SelectedStation.AtisFormat.ClosingStatement.AutoIncludeClosingStatement =
                ClosingStatementAutoIncludeClosingStatement;
        }

        if (SelectedStation.AtisFormat.TransitionLevel.Template.Text != TransitionLevelTextTemplate)
        {
            SelectedStation.AtisFormat.TransitionLevel.Template.Text = TransitionLevelTextTemplate;
        }

        if (SelectedStation.AtisFormat.TransitionLevel.Template.Voice != TransitionLevelVoiceTemplate)
        {
            SelectedStation.AtisFormat.TransitionLevel.Template.Voice = TransitionLevelVoiceTemplate;
        }

        SelectedStation.AtisFormat.TransitionLevel.AirportIcaos = ParseIcaos(TransitionLevelAirports);

        if (SelectedStation.AtisFormat.Notams.Template.Text != NotamsTextTemplate)
        {
            SelectedStation.AtisFormat.Notams.Template.Text = NotamsTextTemplate;
        }

        if (SelectedStation.AtisFormat.Notams.Template.Voice != NotamsVoiceTemplate)
        {
            SelectedStation.AtisFormat.Notams.Template.Voice = NotamsVoiceTemplate;
        }

        if (HasErrors)
        {
            hasErrors = true;
            return false;
        }

        if (_sessionManager.CurrentProfile != null)
        {
            _profileRepository.Save(_sessionManager.CurrentProfile);
        }

        // The free-text separator box only matters while Custom is selected; clear it once the choice is saved.
        if (CloudsTextLayerSeparatorOption != "Custom")
        {
            CloudsTextLayerSeparatorCustom = string.Empty;
        }

        if (TrendCloudsTextLayerSeparatorOption != "Custom")
        {
            TrendCloudsTextLayerSeparatorCustom = string.Empty;
        }

        hasErrors = false;
        return _changeTracker.ApplyChangesIfNeeded();
    }

    private static List<string> ParseIcaos(string? value) =>
        (value ?? string.Empty)
        .Split([' ', ',', ';', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.ToUpperInvariant())
        .Distinct()
        .ToList();

    private static string DescribeRunwayConditionTerm(string key) => key switch
    {
        "ClearAndDry" => "Deposit: clear and dry",
        "Damp" => "Deposit: damp",
        "Wet" => "Deposit: wet",
        "Rime" => "Deposit: rime",
        "DrySnow" => "Deposit: dry snow",
        "WetSnow" => "Deposit: wet snow",
        "Slush" => "Deposit: slush",
        "Ice" => "Deposit: ice",
        "CompactedSnow" => "Deposit: compacted snow",
        "FrozenRuts" => "Deposit: frozen ruts",
        "NotOperational" => "Runway not operational",
        "DepthMillimeter" => "Depth: 1 millimeter",
        "DepthMillimeters" => "Depth: millimeters",
        "DepthCentimeters" => "Depth: centimeters",
        "FrictionGood" => "Friction: good",
        "FrictionMediumToGood" => "Friction: medium to good",
        "FrictionMedium" => "Friction: medium",
        "FrictionMediumToPoor" => "Friction: medium to poor",
        "FrictionPoor" => "Friction: poor",
        "FrictionUnreliable" => "Friction: unreliable",
        _ => key,
    };

    private static VariableFormatMeta ToMeta(string key, VariableFormat format)
    {
        return new VariableFormatMeta(
            key, format.Text.Style.ToString(), format.Text.Suffix, format.Voice.Style.ToString(), format.Voice.Suffix);
    }

    private static NumberStyle ParseStyle(string style)
    {
        return Enum.TryParse<NumberStyle>(style, out var parsed) ? parsed : NumberStyle.Default;
    }

    private static VariableFormat ToFormat(VariableFormatMeta meta)
    {
        return new VariableFormat
        {
            Text = new OutputFormat { Style = ParseStyle(meta.TextStyle), Suffix = meta.TextSuffix ?? string.Empty },
            Voice = new OutputFormat { Style = ParseStyle(meta.VoiceStyle), Suffix = meta.VoiceSuffix ?? string.Empty },
        };
    }

    private static bool FormatsEqual(VariableFormat a, VariableFormat b)
    {
        return a.Text.Style == b.Text.Style && a.Text.Suffix == b.Text.Suffix &&
               a.Voice.Style == b.Voice.Style && a.Voice.Suffix == b.Voice.Suffix;
    }

    // The page indexes match the order of the tabs of the component in the view.
    private static (string Title, int Index)[] GetPages(string component, bool isFaaAtis)
    {
        return component switch
        {
            "Wind" => [("Standard", 0), ("Standard Gust", 1), ("Variable", 2), ("Variable Gust", 3), ("Variable Direction", 4), ("Calm", 5), ("Variable Format", 6)],
            "Visibility" => isFaaAtis
                ? [("Template", 0), ("Fractions (Voice)", 3)]
                : [("Template", 0), ("ICAO Formatting", 1), ("Direction", 2)],
            "Runway Visual Range" => [("Template", 0), ("Voice", 1), ("Text", 2)],
            "Weather" => [("Template", 0), ("Recent Weather", 1), ("Weather Descriptors", 2)],
            "Clouds" => [("Template", 0), ("Options", 1), ("Cloud Types", 2), ("Convective Cloud Types", 3), ("Variable Format", 4)],
            "Temperature" or "Dewpoint" or "Altimeter" => [("Template", 0), ("Variable Format", 1)],
            "Runway Condition" => [("Template", 0), ("Wording", 1)],
            "Trend Forecast" => [("Trend", 0), ("Wind", 1), ("Visibility", 2), ("Present Weather", 3), ("Clouds", 4)],
            "Transition Level" => [("Template", 0), ("Transition Levels", 1)],
            _ => [],
        };
    }

    /// <summary>
    /// Spells out digits left in a voice string, so the preview reads as it is spoken (e.g. 7.5 as "seven point five").
    /// </summary>
    private static string SpellOutNumbers(string voice)
    {
        return Regex.Replace(
            voice,
            @"\d+(\.\d+)?",
            match => match.Groups[1].Success
                ? match.Value.ToSerialFormat() ?? match.Value
                : int.Parse(match.Value, CultureInfo.InvariantCulture).ToWordString());
    }

    /// <summary>
    /// Creates a deep copy of a format section so trend overrides can be edited without touching the prevailing
    /// settings they started from.
    /// </summary>
    /// <typeparam name="T">The format section type.</typeparam>
    /// <param name="value">The value to copy.</param>
    /// <returns>The copied value.</returns>
    private static T CopyFormat<T>(T value) =>
        JsonSerializer.Deserialize<T>(
            JsonSerializer.Serialize(value, SourceGenerationContext.NewDefault.Options),
            SourceGenerationContext.NewDefault.Options)!;

    /// <summary>
    /// Compares two present weather type dictionaries regardless of their order.
    /// </summary>
    private static bool WeatherTypesEqual(
        Dictionary<string, PresentWeather.WeatherDescriptorType> a,
        Dictionary<string, PresentWeather.WeatherDescriptorType> b) =>
        a.Count == b.Count && a.All(kvp => b.TryGetValue(kvp.Key, out var other) &&
            other.Text == kvp.Value.Text && other.Spoken == kvp.Value.Spoken);

    /// <summary>
    /// Compares two cloud type dictionaries regardless of their order.
    /// </summary>
    private static bool CloudTypesEqual(
        Dictionary<string, CloudType> a, Dictionary<string, CloudType> b) =>
        a.Count == b.Count && a.All(kvp => b.TryGetValue(kvp.Key, out var other) &&
            other.Text == kvp.Value.Text && other.Voice == kvp.Value.Voice);

    private void HandleAtisStationChanged(AtisStation? station)
    {
        if (station == null)
        {
            return;
        }

        _changeTracker.ResetChanges();

        SelectedStation = station;

        var items = new List<string>
        {
            "Observation Time",
            "ATIS Issue Time",
            "Wind",
            "Visibility",
            "Runway Visual Range",
            "Weather",
            "Clouds",
            "Temperature",
            "Dewpoint",
            "Altimeter"
        };

        if (!station.IsFaaAtis)
        {
            items.Add("Wind Shear");
            items.Add("Runway Condition");
            items.Add("Remark Wind");
            items.Add("Density Altitude");
            items.Add("Trend Forecast");
            items.Add("Transition Level");
        }

        items.Add("Automatic Observation");
        items.Add("NOTAMs");
        items.Add("Closing Statement");

        FormattingOptions = [.. items];

        if (SelectedFormattingOption == null || !items.Contains(SelectedFormattingOption))
        {
            SelectedFormattingOption = items[0];
        }

        UpdateFormattingPages();

        SpeakWindSpeedLeadingZero = station.AtisFormat.SurfaceWind.SpeakLeadingZero;
        SpeakWindSpeedGroupFormat = station.AtisFormat.SurfaceWind.SpeakWindSpeedGroupFormat;
        MagneticVariationEnabled = station.AtisFormat.SurfaceWind.MagneticVariation.Enabled;
        MagneticVariationValue = station.AtisFormat.SurfaceWind.MagneticVariation.MagneticDegrees.ToString();
        RoutineObservationTime = string.Join(",", station.AtisFormat.ObservationTime.StandardUpdateTime ?? []);
        ObservationTimeTextTemplate = station.AtisFormat.ObservationTime.Template.Text;
        ObservationTimeVoiceTemplate = station.AtisFormat.ObservationTime.Template.Voice;
        AtisTimeTextTemplate = station.AtisFormat.AtisTime.Template.Text;
        AtisTimeVoiceTemplate = station.AtisFormat.AtisTime.Template.Voice;
        StandardWindTextTemplate = station.AtisFormat.SurfaceWind.Standard.Template.Text;
        StandardWindVoiceTemplate = station.AtisFormat.SurfaceWind.Standard.Template.Voice;
        StandardGustWindTextTemplate = station.AtisFormat.SurfaceWind.StandardGust.Template.Text;
        StandardGustWindVoiceTemplate = station.AtisFormat.SurfaceWind.StandardGust.Template.Voice;
        VariableWindTextTemplate = station.AtisFormat.SurfaceWind.Variable.Template.Text;
        VariableWindVoiceTemplate = station.AtisFormat.SurfaceWind.Variable.Template.Voice;
        VariableGustWindTextTemplate = station.AtisFormat.SurfaceWind.VariableGust.Template.Text;
        VariableGustWindVoiceTemplate = station.AtisFormat.SurfaceWind.VariableGust.Template.Voice;
        VariableDirectionWindTextTemplate = station.AtisFormat.SurfaceWind.VariableDirection.Template.Text;
        VariableDirectionWindVoiceTemplate = station.AtisFormat.SurfaceWind.VariableDirection.Template.Voice;
        CalmWindTextTemplate = station.AtisFormat.SurfaceWind.Calm.Template.Text;
        CalmWindVoiceTemplate = station.AtisFormat.SurfaceWind.Calm.Template.Voice;
        CalmWindSpeed = station.AtisFormat.SurfaceWind.Calm.CalmWindSpeed.ToString();
        VisibilityTextTemplate = station.AtisFormat.Visibility.Template.Text;
        VisibilityVoiceTemplate = station.AtisFormat.Visibility.Template.Voice;
        PresentWeatherTextTemplate = station.AtisFormat.PresentWeather.Template.Text;
        PresentWeatherVoiceTemplate = station.AtisFormat.PresentWeather.Template.Voice;
        RecentWeatherVoiceTemplate = station.AtisFormat.RecentWeather.Template.Voice;
        RecentWeatherTextTemplate = station.AtisFormat.RecentWeather.Template.Text;
        CloudsTextTemplate = station.AtisFormat.Clouds.Template.Text;
        CloudsVoiceTemplate = station.AtisFormat.Clouds.Template.Voice;
        CloudsTextLayerSeparator = station.AtisFormat.Clouds.TextLayerSeparator;
        (CloudsTextLayerSeparatorOption, CloudsTextLayerSeparatorCustom) =
            DescribeLayerSeparator(CloudsTextLayerSeparator, " ");
        TemperatureTextTemplate = station.AtisFormat.Temperature.Template.Text;
        TemperatureVoiceTemplate = station.AtisFormat.Temperature.Template.Voice;
        DewpointTextTemplate = station.AtisFormat.Dewpoint.Template.Text;
        DewpointVoiceTemplate = station.AtisFormat.Dewpoint.Template.Voice;
        AltimeterTextTemplate = station.AtisFormat.Altimeter.Template.Text;
        AltimeterVoiceTemplate = station.AtisFormat.Altimeter.Template.Voice;
        ClosingStatementTextTemplate = station.AtisFormat.ClosingStatement.Template.Text;
        ClosingStatementVoiceTemplate = station.AtisFormat.ClosingStatement.Template.Voice;
        VisibilityCavokVoice = station.AtisFormat.Visibility.CavokVoice;

        VisibilityFractionVoice = [];
        foreach (var kvp in station.AtisFormat.Visibility.FractionVoice)
        {
            VisibilityFractionVoice.Add(new TextOverrideMeta(kvp.Key, kvp.Value));
        }

        _changeTracker.TrackChange(nameof(VisibilityFractionVoice), VisibilityFractionVoice.Select(item =>
            new TextOverrideMeta(item.Key, item.Text)).ToList());

        RvrVoicePhrases = [];
        foreach (var key in Vatsim.Vatis.Profiles.AtisFormat.Nodes.RunwayVisualRange.DefaultVoicePhrases().Keys)
        {
            RvrVoicePhrases.Add(new TextOverrideMeta(
                key, station.AtisFormat.RunwayVisualRange.GetVoicePhrase(key)));
        }

        _changeTracker.TrackChange(nameof(RvrVoicePhrases), RvrVoicePhrases.Select(item =>
            new TextOverrideMeta(item.Key, item.Text)).ToList());

        CloudAltitudeFormats = [ToMeta("altitude", station.AtisFormat.Clouds.AltitudeFormat)];
        _changeTracker.TrackChange(nameof(CloudAltitudeFormats), CloudAltitudeFormats.Select(item =>
            new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
        VisibilityCavokText = station.AtisFormat.Visibility.CavokText;
        RvrSpokenText = station.AtisFormat.RunwayVisualRange.SpokenText;
        RvrTextTemplate = station.AtisFormat.RunwayVisualRange.Template.Text
            ?? Vatsim.Vatis.Profiles.AtisFormat.Nodes.RunwayVisualRange.DefaultTemplate;
        RvrVoiceTemplate = station.AtisFormat.RunwayVisualRange.Template.Voice
            ?? Vatsim.Vatis.Profiles.AtisFormat.Nodes.RunwayVisualRange.DefaultTemplate;
        RvrTendencyNeutralText = station.AtisFormat.RunwayVisualRange.NeutralTendency;
        RvrTendencyGoingUpText = station.AtisFormat.RunwayVisualRange.GoingUpTendency;
        RvrTendencyGoingDownText = station.AtisFormat.RunwayVisualRange.GoingDownTendency;
        CloudsIdentifyCeilingLayerTextAtis = station.AtisFormat.Clouds.IdentifyCeilingLayerTextAtis;
        CloudCeilingLayerPrefixTextAtis = station.AtisFormat.Clouds.TextAtisCeilingPrefix;
        CloudsIdentifyCeilingLayer = station.AtisFormat.Clouds.IdentifyCeilingLayer;
        CloudsConvertToMetric = station.AtisFormat.Clouds.ConvertToMetric;
        CloudHeightAltitudeInHundreds = station.AtisFormat.Clouds.IsAltitudeInHundreds;
        UndeterminedLayerAltitudeText = station.AtisFormat.Clouds.UndeterminedLayerAltitude.Text;
        UndeterminedLayerAltitudeVoice = station.AtisFormat.Clouds.UndeterminedLayerAltitude.Voice;
        UndeterminedVerticalVisibilityText = station.AtisFormat.Clouds.UndeterminedVerticalVisibility.Text;
        UndeterminedVerticalVisibilityVoice = station.AtisFormat.Clouds.UndeterminedVerticalVisibility.Voice;
        AutomaticCbDetectionText = station.AtisFormat.Clouds.AutomaticCbDetection.Text;
        AutomaticCbDetectionVoice = station.AtisFormat.Clouds.AutomaticCbDetection.Voice;
        TemperatureUsePlusPrefix = station.AtisFormat.Temperature.UsePlusPrefix;
        TemperatureSpeakLeadingZero = station.AtisFormat.Temperature.SpeakLeadingZero;
        DewpointUsePlusPrefix = station.AtisFormat.Dewpoint.UsePlusPrefix;
        DewpointSpeakLeadingZero = station.AtisFormat.Dewpoint.SpeakLeadingZero;
        AltimeterSpeakDecimal = station.AtisFormat.Altimeter.PronounceDecimal;
        NosigTextValue = station.AtisFormat.Trend.NosigText;
        NosigVoiceValue = station.AtisFormat.Trend.NosigVoice;
        BecomingTextValue = station.AtisFormat.Trend.BecomingText;
        BecomingVoiceValue = station.AtisFormat.Trend.BecomingVoice;
        TemporaryTextValue = station.AtisFormat.Trend.TemporaryText;
        TemporaryVoiceValue = station.AtisFormat.Trend.TemporaryVoice;
        TrendTemplateText = station.AtisFormat.Trend.TemplateText;
        TrendTemplateVoice = station.AtisFormat.Trend.TemplateVoice;
        TrendNotAvailableTextValue = station.AtisFormat.Trend.NotAvailableText;
        TrendNotAvailableVoiceValue = station.AtisFormat.Trend.NotAvailableVoice;
        LoadTrendConditionFields(station);
        RunwayConditionText = station.AtisFormat.RunwayCondition.TextTemplate;
        RunwayConditionVoice = station.AtisFormat.RunwayCondition.VoiceTemplate;

        RunwayConditionTerms = [];
        foreach (var item in RunwayCondition.DefaultTerms())
        {
            var term = station.AtisFormat.RunwayCondition.Terms.GetValueOrDefault(item.Key, item.Value);
            RunwayConditionTerms.Add(new RunwayConditionTermMeta(item.Key, DescribeRunwayConditionTerm(item.Key),
                term.Voice, term.Text));
        }

        _changeTracker.TrackChange(nameof(RunwayConditionTerms), RunwayConditionTerms.ToList());
        RemarkWindText = station.AtisFormat.RemarkWind.TextTemplate;
        RemarkWindVoice = station.AtisFormat.RemarkWind.VoiceTemplate;
        DensityAltitudeText = station.AtisFormat.DensityAltitude.TextTemplate;
        DensityAltitudeVoice = station.AtisFormat.DensityAltitude.VoiceTemplate;
        var densityAltitudeFormat = ToMeta("altitude", station.AtisFormat.DensityAltitude.Format);
        DensityAltitudeTextStyle = densityAltitudeFormat.TextStyle;
        DensityAltitudeTextSuffix = densityAltitudeFormat.TextSuffix;
        DensityAltitudeVoiceStyle = densityAltitudeFormat.VoiceStyle;
        DensityAltitudeVoiceSuffix = densityAltitudeFormat.VoiceSuffix;
        AutoObservationText = station.AtisFormat.AutoObservation.TextTemplate;
        AutoObservationVoice = station.AtisFormat.AutoObservation.VoiceTemplate;
        RunwayWindShearText = station.AtisFormat.WindShear.RunwayText;
        RunwayWindShearVoice = station.AtisFormat.WindShear.RunwayVoice;
        AllRunwayWindShearText = station.AtisFormat.WindShear.AllRunwayText;
        AllRunwayWindShearVoice = station.AtisFormat.WindShear.AllRunwayVoice;
        NotamsTextTemplate = station.AtisFormat.Notams.Template.Text;
        NotamsVoiceTemplate = station.AtisFormat.Notams.Template.Voice;
        ClosingStatementAutoIncludeClosingStatement =
            station.AtisFormat.ClosingStatement.AutoIncludeClosingStatement;

        PresentWeatherTypes = [];
        foreach (var kvp in station.AtisFormat.PresentWeather.PresentWeatherTypes.OrderBy(n => n.Key))
        {
            PresentWeatherTypes.Add(new PresentWeatherMeta(kvp.Key, kvp.Value.Text, kvp.Value.Spoken));
        }

        // Track initial PresentWeatherTypes.
        _changeTracker.TrackChange(nameof(PresentWeatherTypes), PresentWeatherTypes?.Select(item =>
            new PresentWeatherMeta(item.Key, item.Text, item.Spoken)).ToList());

        _isSelectedCeilingLayersInitialized = false;

        SelectedCeilingLayers = [];
        foreach (var item in station.AtisFormat.Clouds.CloudCeilingLayerTypes)
        {
            SelectedCeilingLayers.Add(item);
        }

        // Track initial ceiling types
        _changeTracker.TrackChange(nameof(SelectedCeilingLayers), SelectedCeilingLayers.ToList());
        _isSelectedCeilingLayersInitialized = true;

        CloudTypes = [];
        foreach (var item in station.AtisFormat.Clouds.Types)
        {
            CloudTypes.Add(new CloudTypeMeta(item.Key, item.Value.Voice, item.Value.Text));
        }

        // Track initial CloudTypes.
        _changeTracker.TrackChange(nameof(CloudTypes), CloudTypes?.Select(item =>
            new CloudTypeMeta(item.Acronym, item.Spoken, item.Text)).ToList());

        ConvectiveCloudTypes = [];
        foreach (var item in station.AtisFormat.Clouds.ConvectiveTypes)
        {
            ConvectiveCloudTypes.Add(new ConvectiveCloudTypeMeta(
                item.Key,
                item.Value,
                station.AtisFormat.Clouds.ConvectiveTypesText.GetValueOrDefault(item.Key, item.Key)));
        }

        // Track initial ConvectiveCloudTypes.
        _changeTracker.TrackChange(nameof(ConvectiveCloudTypes), ConvectiveCloudTypes?.Select(item =>
            new ConvectiveCloudTypeMeta(item.Key, item.Value, item.Text)).ToList());

        WindVariableFormats = [];
        foreach (var key in new[] { "wind_dir", "wind_spd", "wind_gust", "wind_vmin", "wind_vmax" })
        {
            WindVariableFormats.Add(ToMeta(
                key, station.AtisFormat.SurfaceWind.VariableFormats.GetValueOrDefault(key) ?? new VariableFormat()));
        }

        _changeTracker.TrackChange(nameof(WindVariableFormats), WindVariableFormats.Select(item =>
            new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());

        AltimeterVariableFormats = [];
        foreach (var key in new[] { "altimeter", "text", "inhg", "hpa", "qfe" })
        {
            AltimeterVariableFormats.Add(ToMeta(
                key, station.AtisFormat.Altimeter.VariableFormats.GetValueOrDefault(key) ?? new VariableFormat()));
        }

        TemperatureVariableFormats = [ToMeta("temp", station.AtisFormat.Temperature.Format)];
        DewpointVariableFormats = [ToMeta("dewpoint", station.AtisFormat.Dewpoint.Format)];

        _changeTracker.TrackChange(nameof(AltimeterVariableFormats), AltimeterVariableFormats.Select(item =>
            new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
        _changeTracker.TrackChange(nameof(TemperatureVariableFormats), TemperatureVariableFormats.Select(item =>
            new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
        _changeTracker.TrackChange(nameof(DewpointVariableFormats), DewpointVariableFormats.Select(item =>
            new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());

        VisibilityFormatRules = [];
        foreach (var rule in station.AtisFormat.Visibility.FormatRules)
        {
            VisibilityFormatRules.Add(rule with { });
        }

        UpdateVisibilityFormatRulesPreview();
        _changeTracker.TrackChange(nameof(VisibilityFormatRules), VisibilityFormatRules.Select(item => item with { }).ToList());

        VisibilityDirections = [];
        foreach (var key in new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" })
        {
            VisibilityDirections.Add(new VisibilityDirectionMeta(
                key,
                station.AtisFormat.Visibility.DirectionText.GetValueOrDefault(key, key),
                station.AtisFormat.Visibility.GetDirectionVoice(key)));
        }

        _changeTracker.TrackChange(nameof(VisibilityDirections), VisibilityDirections.Select(item =>
            new VisibilityDirectionMeta(item.Key, item.Text, item.Voice)).ToList());

        RvrTendencyTexts = [];
        foreach (var key in new[] { "N", "U", "D" })
        {
            RvrTendencyTexts.Add(new TextOverrideMeta(
                key, station.AtisFormat.RunwayVisualRange.TendencyText.GetValueOrDefault(key, key)));
        }

        _changeTracker.TrackChange(nameof(RvrTendencyTexts), RvrTendencyTexts.Select(item =>
            new TextOverrideMeta(item.Key, item.Text)).ToList());

        TransitionLevelTextTemplate = station.AtisFormat.TransitionLevel.Template.Text;
        TransitionLevelVoiceTemplate = station.AtisFormat.TransitionLevel.Template.Voice;
        TransitionLevelAirports = string.Join(" ", station.AtisFormat.TransitionLevel.AirportIcaos);

        TransitionLevels = [];
        foreach (var item in station.AtisFormat.TransitionLevel.Values.OrderBy(x => x.Low))
        {
            TransitionLevels.Add(item);
        }

        // Track initial TransitionLevels.
        _changeTracker.TrackChange(nameof(TransitionLevels), TransitionLevels?.Select(item =>
            new TransitionLevelMeta(item.Low, item.High, item.Altitude)).ToList());

        if (PresentWeatherTypes != null)
        {
            FilteredPresentWeatherTypes = new ObservableCollection<PresentWeatherMeta>(PresentWeatherTypes);
            FilterPresentWeatherTypes();
        }
    }

    private async Task HandleAddTransitionLevel()
    {
        if (DialogOwner == null || SelectedStation == null)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (lifetime.MainWindow == null)
            {
                return;
            }

            string? previousQnhLow = null;
            string? previousQnhHigh = null;
            string? previousTransitionLevel = null;

            var dialog = _windowFactory.CreateTransitionLevelDialog();
            dialog.Topmost = lifetime.MainWindow.Topmost;
            if (dialog.DataContext is TransitionLevelDialogViewModel context)
            {
                context.QnhLow = previousQnhLow;
                context.QnhHigh = previousQnhHigh;
                context.TransitionLevel = previousTransitionLevel;

                context.DialogResultChanged += (_, dialogResult) =>
                {
                    if (dialogResult == DialogResult.Ok)
                    {
                        context.ClearAllErrors();

                        previousQnhLow = context.QnhLow;
                        previousQnhHigh = context.QnhHigh;
                        previousTransitionLevel = context.TransitionLevel;

                        if (string.IsNullOrEmpty(context.QnhLow))
                        {
                            context.RaiseError("QnhLow", "Value is required.");
                        }

                        if (string.IsNullOrEmpty(context.QnhHigh))
                        {
                            context.RaiseError("QnhHigh", "Value is required.");
                        }

                        if (string.IsNullOrEmpty(context.TransitionLevel))
                        {
                            context.RaiseError("TransitionLevel", "Value is required.");
                        }

                        int.TryParse(context.QnhLow, out var intLow);
                        int.TryParse(context.QnhHigh, out var intHigh);
                        int.TryParse(context.TransitionLevel, out var intLevel);

                        if (SelectedStation.AtisFormat.TransitionLevel.Values.Any(
                                x =>
                                    x.Low == intLow && x.High == intHigh))
                        {
                            context.RaiseError("QnhLow", "Duplicate transition level.");
                        }

                        if (context.HasErrors)
                        {
                            return;
                        }

                        SelectedStation.AtisFormat.TransitionLevel.Values.Add(
                            new TransitionLevelMeta(intLow, intHigh, intLevel));

                        TransitionLevels = [];
                        var sorted = SelectedStation.AtisFormat.TransitionLevel.Values.OrderBy(x => x.Low);
                        foreach (var item in sorted)
                        {
                            TransitionLevels.Add(item);
                        }

                        if (_sessionManager.CurrentProfile != null)
                        {
                            _profileRepository.Save(_sessionManager.CurrentProfile);
                        }
                    }
                };
                await dialog.ShowDialog((Window)DialogOwner);
            }
        }
    }

    private async Task HandleDeleteTransitionLevel(TransitionLevelMeta? obj)
    {
        if (obj == null || TransitionLevels == null || DialogOwner == null || SelectedStation == null)
        {
            return;
        }

        if (await MessageBox.ShowDialog(
                (Window)DialogOwner,
                "Are you sure you want to delete the selected transition level?",
                "Confirm",
                MessageBoxButton.YesNo,
                MessageBoxIcon.Information) == MessageBoxResult.Yes)
        {
            if (TransitionLevels.Remove(obj))
            {
                SelectedStation.AtisFormat.TransitionLevel.Values.Remove(obj);
                if (_sessionManager.CurrentProfile != null)
                {
                    _profileRepository.Save(_sessionManager.CurrentProfile);
                }
            }
        }
    }

    private void HandleAddVisibilityFormatRule()
    {
        if (VisibilityFormatRules == null)
        {
            return;
        }

        var from = new[] { 5000, 1000, 0 }.FirstOrDefault(f => VisibilityFormatRules.All(r => r.FromMeters != f), -1);
        if (from < 0)
        {
            from = VisibilityFormatRules.Max(r => r.FromMeters) + 1000;
        }

        VisibilityFormatRules.Add(new VisibilityFormatRule(from, VisibilityFormatRule.KilometersToken + " KM", VisibilityFormatRule.KilometersToken + " kilometers"));
        UpdateVisibilityFormatRulesPreview();
        _changeTracker.TrackChange(nameof(VisibilityFormatRules), VisibilityFormatRules.Select(item => item with { }).ToList());
    }

    private void HandleDeleteVisibilityFormatRule(VisibilityFormatRule? rule)
    {
        if (rule == null || VisibilityFormatRules == null)
        {
            return;
        }

        VisibilityFormatRules.Remove(rule);
        UpdateVisibilityFormatRulesPreview();
        _changeTracker.TrackChange(nameof(VisibilityFormatRules), VisibilityFormatRules.Select(item => item with { }).ToList());
    }

    private void UpdateFormattingPages()
    {
        var pages = SelectedFormattingOption == null
            ? []
            : GetPages(SelectedFormattingOption, SelectedStation?.IsFaaAtis ?? false);

        FormattingPages = [.. pages.Select(p => new FormattingPage(p.Title, p.Index))];
        SelectedFormattingPageItem = FormattingPages.FirstOrDefault();
        SelectedFormattingPage = SelectedFormattingPageItem?.Index ?? 0;
    }

    private void UpdateVisibilityFormatRulesPreview()
    {
        var rules = VisibilityFormatRules?.ToList();
        VisibilityFormatRulesPreview = new[] { 800, 5000, 7500, 9999 }
            .Select(m => new VisibilityFormatPreview(
                m.ToString("D4"),
                VisibilityFormatRule.ApplyText(rules, m),
                SpellOutNumbers(VisibilityFormatRule.ApplyVoice(rules, m))))
            .Append(new VisibilityFormatPreview("CAVOK", VisibilityCavokText ?? string.Empty, VisibilityCavokVoice ?? string.Empty))
            .ToList();
    }

    /// <summary>
    /// Loads the trend condition editor fields from the station, using the trend overrides when they are set and the
    /// prevailing formats otherwise.
    /// </summary>
    /// <param name="station">The station to load from.</param>
    private void LoadTrendConditionFields(AtisStation station)
    {
        var wind = station.AtisFormat.Trend.SurfaceWind ?? station.AtisFormat.SurfaceWind;
        TrendWindStandardText = wind.Standard.Template.Text;
        TrendWindStandardVoice = wind.Standard.Template.Voice;
        TrendWindStandardGustText = wind.StandardGust.Template.Text;
        TrendWindStandardGustVoice = wind.StandardGust.Template.Voice;
        TrendWindVariableText = wind.Variable.Template.Text;
        TrendWindVariableVoice = wind.Variable.Template.Voice;
        TrendWindVariableGustText = wind.VariableGust.Template.Text;
        TrendWindVariableGustVoice = wind.VariableGust.Template.Voice;

        var visibility = station.AtisFormat.Trend.Visibility ?? station.AtisFormat.Visibility;
        TrendVisibilityTextTemplate = visibility.Template.Text;
        TrendVisibilityVoiceTemplate = visibility.Template.Voice;
        TrendCavokText = visibility.CavokText;
        TrendCavokVoice = visibility.CavokVoice;

        var presentWeather = station.AtisFormat.Trend.PresentWeather ?? station.AtisFormat.PresentWeather;
        TrendPresentWeatherTypes = [];
        foreach (var kvp in presentWeather.PresentWeatherTypes.OrderBy(n => n.Key))
        {
            TrendPresentWeatherTypes.Add(new PresentWeatherMeta(kvp.Key, kvp.Value.Text, kvp.Value.Spoken));
        }

        // Track the initial trend present weather types.
        _changeTracker.TrackChange(nameof(TrendPresentWeatherTypes), TrendPresentWeatherTypes?.Select(item =>
            new PresentWeatherMeta(item.Key, item.Text, item.Spoken)).ToList());

        var clouds = station.AtisFormat.Trend.Clouds ?? station.AtisFormat.Clouds;
        TrendCloudsTextTemplate = clouds.Template.Text;
        TrendCloudsVoiceTemplate = clouds.Template.Voice;
        TrendCloudsTextLayerSeparator = clouds.TextLayerSeparator;
        (TrendCloudsTextLayerSeparatorOption, TrendCloudsTextLayerSeparatorCustom) =
            DescribeLayerSeparator(TrendCloudsTextLayerSeparator, " ");
        TrendCloudTypes = [];
        foreach (var item in clouds.Types)
        {
            TrendCloudTypes.Add(new CloudTypeMeta(item.Key, item.Value.Voice, item.Value.Text));
        }

        // Track the initial trend cloud types.
        _changeTracker.TrackChange(nameof(TrendCloudTypes), TrendCloudTypes?.Select(item =>
            new CloudTypeMeta(item.Acronym, item.Spoken, item.Text)).ToList());
    }

    private void HandleCellEditEnding(DataGridCellEndEditEventArgEx e)
    {
        if (e.Args.EditAction == DataGridEditAction.Commit)
        {
            switch (e.DataGridName)
            {
                case nameof(PresentWeatherTypes):
                    _changeTracker.TrackChange(nameof(PresentWeatherTypes), PresentWeatherTypes?.Select(item =>
                        new PresentWeatherMeta(item.Key, item.Text, item.Spoken)).ToList());
                    break;
                case nameof(CloudTypes):
                    _changeTracker.TrackChange(nameof(CloudTypes), CloudTypes?.Select(item =>
                        new CloudTypeMeta(item.Acronym, item.Spoken, item.Text)).ToList());
                    break;
                case nameof(TrendPresentWeatherTypes):
                    _changeTracker.TrackChange(nameof(TrendPresentWeatherTypes), TrendPresentWeatherTypes?.Select(item =>
                        new PresentWeatherMeta(item.Key, item.Text, item.Spoken)).ToList());
                    break;
                case nameof(TrendCloudTypes):
                    _changeTracker.TrackChange(nameof(TrendCloudTypes), TrendCloudTypes?.Select(item =>
                        new CloudTypeMeta(item.Acronym, item.Spoken, item.Text)).ToList());
                    break;
                case nameof(RunwayConditionTerms):
                    _changeTracker.TrackChange(nameof(RunwayConditionTerms), RunwayConditionTerms?.ToList());
                    break;
                case nameof(ConvectiveCloudTypes):
                    _changeTracker.TrackChange(nameof(ConvectiveCloudTypes), ConvectiveCloudTypes?.Select(item =>
                        new ConvectiveCloudTypeMeta(item.Key, item.Value, item.Text)).ToList());
                    break;
                case nameof(VisibilityFormatRules):
                    UpdateVisibilityFormatRulesPreview();
                    _changeTracker.TrackChange(nameof(VisibilityFormatRules), VisibilityFormatRules?.Select(item => item with { }).ToList());
                    break;
                case nameof(VisibilityFractionVoice):
                    _changeTracker.TrackChange(nameof(VisibilityFractionVoice), VisibilityFractionVoice?.Select(item =>
                        new TextOverrideMeta(item.Key, item.Text)).ToList());
                    break;
                case nameof(RvrVoicePhrases):
                    _changeTracker.TrackChange(nameof(RvrVoicePhrases), RvrVoicePhrases?.Select(item =>
                        new TextOverrideMeta(item.Key, item.Text)).ToList());
                    break;
                case nameof(CloudAltitudeFormats):
                    _changeTracker.TrackChange(nameof(CloudAltitudeFormats), CloudAltitudeFormats?.Select(item =>
                        new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
                    break;
                case nameof(WindVariableFormats):
                    _changeTracker.TrackChange(nameof(WindVariableFormats), WindVariableFormats?.Select(item =>
                        new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
                    break;
                case nameof(AltimeterVariableFormats):
                    _changeTracker.TrackChange(nameof(AltimeterVariableFormats), AltimeterVariableFormats?.Select(item =>
                        new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
                    break;
                case nameof(TemperatureVariableFormats):
                    _changeTracker.TrackChange(nameof(TemperatureVariableFormats), TemperatureVariableFormats?.Select(item =>
                        new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
                    break;
                case nameof(DewpointVariableFormats):
                    _changeTracker.TrackChange(nameof(DewpointVariableFormats), DewpointVariableFormats?.Select(item =>
                        new VariableFormatMeta(item.Key, item.TextStyle, item.TextSuffix, item.VoiceStyle, item.VoiceSuffix)).ToList());
                    break;
                case nameof(VisibilityDirections):
                    _changeTracker.TrackChange(nameof(VisibilityDirections), VisibilityDirections?.Select(item =>
                        new VisibilityDirectionMeta(item.Key, item.Text, item.Voice)).ToList());
                    break;
                case nameof(RvrTendencyTexts):
                    _changeTracker.TrackChange(nameof(RvrTendencyTexts), RvrTendencyTexts?.Select(item =>
                        new TextOverrideMeta(item.Key, item.Text)).ToList());
                    break;
                case nameof(TransitionLevels):
                    _changeTracker.TrackChange(nameof(TransitionLevels), TransitionLevels?.Select(item =>
                        new TransitionLevelMeta(item.Low, item.High, item.Altitude)).ToList());
                    break;
            }
        }
    }

    private void HandleTemplateVariableClicked(string? variable)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (lifetime.MainWindow == null)
            {
                return;
            }

            var topLevel = TopLevel.GetTopLevel(lifetime.MainWindow);
            var focusedElement = topLevel?.FocusManager?.GetFocusedElement();

            if (focusedElement is Visual focusedVisual &&
                (focusedVisual as DataGrid ?? focusedVisual.FindAncestorOfType<DataGrid>()) is
                { Name: "VisibilityFormatRules" } rulesGrid)
            {
                InsertIntoVisibilityFormatRuleCell(rulesGrid, variable);
                return;
            }

            if (focusedElement is Visual focusedCloudVisual &&
                (focusedCloudVisual as DataGrid ?? focusedCloudVisual.FindAncestorOfType<DataGrid>()) is
                { Name: "CloudTypes" or "TrendCloudTypes" } cloudGrid)
            {
                InsertIntoCloudTypeCell(cloudGrid, variable);
                return;
            }

            if (variable?.Replace("__", "_") == QfeElevationToken &&
                focusedElement is TemplateVariableTextBox or TextArea)
            {
                _ = PromptForQfeElevation(focusedElement);
                return;
            }

            if (focusedElement is TemplateVariableTextBox focusedTextBox)
            {
                // The raw runway condition is only meaningful in the text ATIS.
                if (variable == "{raw}" && focusedTextBox.Name == "RunwayConditionVoiceTextBox")
                {
                    return;
                }

                focusedTextBox.Text += variable?.Replace("__", "_");
                focusedTextBox.CaretIndex = focusedTextBox.Text.Length;
            }

            if (focusedElement is TextArea focusedTextEditor)
            {
                focusedTextEditor.Document.Text += variable?.Replace("__", "_");
                focusedTextEditor.Caret.Offset = focusedTextEditor.Document.Text.Length;
            }
        }
    }

    // Asks for the field elevation and inserts the QFE variable with it, e.g. {qfe|328}.
    private async Task PromptForQfeElevation(IInputElement target)
    {
        if (DialogOwner == null)
        {
            return;
        }

        var dialog = _windowFactory.CreateUserInputDialog();
        if (dialog.DataContext is not UserInputDialogViewModel context)
        {
            return;
        }

        context.Title = "QFE Elevation";
        context.Prompt = "Field elevation in feet:";
        context.DialogResultChanged += (_, dialogResult) =>
        {
            if (dialogResult != DialogResult.Ok)
            {
                return;
            }

            context.ClearError();
            if (!int.TryParse(context.UserValue?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var elevation))
            {
                context.SetError("Enter the elevation as a whole number of feet (e.g. 328).");
                return;
            }

            var text = $"{{qfe|{elevation}}}";
            switch (target)
            {
                case TemplateVariableTextBox textBox:
                    textBox.Text += text;
                    textBox.CaretIndex = textBox.Text.Length;
                    break;
                case TextArea textArea:
                    textArea.Document.Text += text;
                    textArea.Caret.Offset = textArea.Document.Text.Length;
                    break;
            }

            target.Focus();
        };

        await dialog.ShowDialog((Window)DialogOwner);
    }

    private void InsertIntoVisibilityFormatRuleCell(DataGrid grid, string? token)
    {
        if (string.IsNullOrEmpty(token) || grid.SelectedItem == null || grid.CurrentColumn is not { } column)
        {
            return;
        }

        var header = column.Header as string;
        if (header is not ("Text" or "Voice") || (token == VisibilityFormatRule.RawToken && header == "Voice"))
        {
            return;
        }

        if (column.GetCellContent(grid.SelectedItem) is not TextBox)
        {
            grid.BeginEdit();
        }

        if (column.GetCellContent(grid.SelectedItem) is not TextBox editor)
        {
            return;
        }

        var text = editor.Text ?? string.Empty;
        var start = Math.Min(editor.SelectionStart, editor.SelectionEnd);
        var end = Math.Max(editor.SelectionStart, editor.SelectionEnd);
        editor.Text = text[..start] + token + text[end..];
        editor.CaretIndex = start + token.Length;
        editor.Focus();
    }

    // Appends a cloud variable to the Text or Spoken cell being edited in the cloud types grid.
    private void InsertIntoCloudTypeCell(DataGrid grid, string? token)
    {
        if (string.IsNullOrEmpty(token) || grid.SelectedItem == null || grid.CurrentColumn is not { } column)
        {
            return;
        }

        if (column.Header as string is not ("Text" or "Spoken"))
        {
            return;
        }

        if (column.GetCellContent(grid.SelectedItem) is not TextBox)
        {
            grid.BeginEdit();
        }

        if (column.GetCellContent(grid.SelectedItem) is not TextBox editor)
        {
            return;
        }

        var text = editor.Text ?? string.Empty;
        var start = Math.Min(editor.SelectionStart, editor.SelectionEnd);
        var end = Math.Max(editor.SelectionStart, editor.SelectionEnd);
        editor.Text = text[..start] + token + text[end..];
        editor.CaretIndex = start + token.Length;
        editor.Focus();
    }

    private void FilterPresentWeatherTypes()
    {
        if (_presentWeatherTypes == null)
            return;

        var filtered = string.IsNullOrWhiteSpace(_presentWeatherSearchTerm)
            ? _presentWeatherTypes
            : _presentWeatherTypes.Where(MatchesSearchTerm);

        FilteredPresentWeatherTypes ??= [];
        FilteredPresentWeatherTypes.Clear();
        foreach (var item in filtered)
        {
            FilteredPresentWeatherTypes.Add(item);
        }
    }

    private bool MatchesSearchTerm(PresentWeatherMeta weather)
    {
        if (string.IsNullOrWhiteSpace(_presentWeatherSearchTerm))
            return true;

        return (PresentWeatherFilterAcronym && weather.Key.Contains(_presentWeatherSearchTerm, StringComparison.InvariantCultureIgnoreCase)) ||
               (PresentWeatherFilterText && weather.Text.Contains(_presentWeatherSearchTerm, StringComparison.InvariantCultureIgnoreCase)) ||
               (PresentWeatherFilterSpoken && weather.Spoken.Contains(_presentWeatherSearchTerm, StringComparison.InvariantCultureIgnoreCase));
    }

    private void OnSelectedCeilingLayersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_isSelectedCeilingLayersInitialized)
            return;

        if (_selectedCeilingLayers != null)
            _changeTracker.TrackChange(nameof(SelectedCeilingLayers), _selectedCeilingLayers.ToList());
    }
}
