// <copyright file="PresetsViewModel.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using ReactiveUI;
using Serilog;
using Vatsim.Vatis.Atis;
using Vatsim.Vatis.Atis.Extensions;
using Vatsim.Vatis.Events;
using Vatsim.Vatis.Events.EventBus;
using Vatsim.Vatis.Profiles;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Sessions;
using Vatsim.Vatis.Ui.Common;
using Vatsim.Vatis.Ui.Controls;
using Vatsim.Vatis.Ui.Dialogs;
using Vatsim.Vatis.Ui.Dialogs.MessageBox;
using Vatsim.Vatis.Ui.Models;
using Vatsim.Vatis.Voice.Audio;
using Vatsim.Vatis.Weather;

namespace Vatsim.Vatis.Ui.ViewModels.AtisConfiguration;

/// <summary>
/// Provides the ViewModel for managing ATIS presets and configurations.
/// </summary>
public class PresetsViewModel : ReactiveViewModelBase, IDisposable, ISpokenTextSource
{
    private readonly IMetarRepository _metarRepository;
    private readonly IProfileRepository _profileRepository;
    private readonly ISessionManager _sessionManager;
    private readonly IWindowFactory _windowFactory;
    private readonly IAtisBuilder _atisBuilder;
    private readonly CompositeDisposable _disposables = [];
    private readonly ChangeTracker _changeTracker = new();
    private bool _hasUnsavedChanges;
    private ObservableCollection<AtisPreset>? _presets;
    private List<ICompletionData> _contractionCompletionData = new();
    private AtisStation? _selectedStation;
    private AtisPreset? _selectedPreset;
    private int _selectedSubTabIndex = 1;
    private bool _useExternalAtisGenerator;
    private string _externalGeneratorTextUrl = string.Empty;
    private string _externalGeneratorVoiceUrl = string.Empty;
    private string _externalGeneratorArrivalRunways = string.Empty;
    private string _externalGeneratorDepartureRunways = string.Empty;
    private string _externalGeneratorApproaches = string.Empty;
    private string _externalGeneratorRemarks = string.Empty;
    private string _arrivalRunways = string.Empty;
    private string _departureRunways = string.Empty;
    private string _atisTemplateText = string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="PresetsViewModel"/> class.
    /// </summary>
    /// <param name="windowFactory">The factory for creating window instances.</param>
    /// <param name="metarRepository">The repository interface for accessing METAR data.</param>
    /// <param name="profileRepository">The repository interface for managing profiles.</param>
    /// <param name="sessionManager">The session manager for handling session-related activities.</param>
    /// <param name="atisBuilder">The ATIS builder service.</param>
    public PresetsViewModel(
        IWindowFactory windowFactory,
        IMetarRepository metarRepository,
        IProfileRepository profileRepository,
        ISessionManager sessionManager,
        IAtisBuilder atisBuilder)
    {
        _windowFactory = windowFactory;
        _metarRepository = metarRepository;
        _profileRepository = profileRepository;
        _sessionManager = sessionManager;
        _atisBuilder = atisBuilder;

        AtisStationChanged = ReactiveCommand.Create<AtisStation>(HandleUpdateProperties);
        SelectedPresetChanged = ReactiveCommand.Create<AtisPreset>(HandleSelectedPresetChanged);
        NewPresetCommand = ReactiveCommand.CreateFromTask(HandleNewPreset);
        RenamePresetCommand = ReactiveCommand.CreateFromTask(HandleRenamePreset);
        CopyPresetCommand = ReactiveCommand.CreateFromTask(HandleCopyPreset);
        DeletePresetCommand = ReactiveCommand.CreateFromTask(HandleDeletePreset);
        OpenSortPresetsDialogCommand = ReactiveCommand.CreateFromTask(HandleOpenSortPresetsDialog);
        TemplateVariableClicked = ReactiveCommand.Create<string>(HandleTemplateVariableClicked);
        TestInSandboxCommand = ReactiveCommand.Create(HandleTestInSandbox);

        _changeTracker.HasUnsavedChangesObservable.ObserveOn(RxSchedulers.MainThreadScheduler).Subscribe(hasUnsavedChanges =>
        {
            HasUnsavedChanges = hasUnsavedChanges;
        }).DisposeWith(_disposables);

        _disposables.Add(AtisStationChanged);
        _disposables.Add(SelectedPresetChanged);
        _disposables.Add(NewPresetCommand);
        _disposables.Add(RenamePresetCommand);
        _disposables.Add(CopyPresetCommand);
        _disposables.Add(DeletePresetCommand);
        _disposables.Add(OpenSortPresetsDialogCommand);
        _disposables.Add(TemplateVariableClicked);
        _disposables.Add(TestInSandboxCommand);

        _disposables.Add(EventBus.Instance.Subscribe<ContractionsUpdated>(evt =>
        {
            if (evt.StationId == SelectedStation?.Id)
            {
                PopulateContractions();
            }
        }));
    }

    /// <summary>
    /// Occurs when the user asks to test the selected preset in the sandbox, after its changes have been applied.
    /// </summary>
    public event Action<AtisPreset>? TestInSandboxRequested;

    /// <summary>
    /// Gets or sets the owner of a dialog associated with this instance.
    /// </summary>
    public IDialogOwner? DialogOwner { get; set; }

    /// <summary>
    /// Gets a command that handles changes to the ATIS station.
    /// </summary>
    public ReactiveCommand<AtisStation, Unit> AtisStationChanged { get; }

    /// <summary>
    /// Gets a command that handles changes to the selected preset.
    /// </summary>
    public ReactiveCommand<AtisPreset, Unit> SelectedPresetChanged { get; }

    /// <summary>
    /// Gets a command that creates a new ATIS preset.
    /// </summary>
    public ReactiveCommand<Unit, Unit> NewPresetCommand { get; }

    /// <summary>
    /// Gets a command that renames the selected preset.
    /// </summary>
    public ReactiveCommand<Unit, Unit> RenamePresetCommand { get; }

    /// <summary>
    /// Gets a command that copies the selected preset.
    /// </summary>
    public ReactiveCommand<Unit, Unit> CopyPresetCommand { get; }

    /// <summary>
    /// Gets a command that deletes the selected preset.
    /// </summary>
    public ReactiveCommand<Unit, Unit> DeletePresetCommand { get; }

    /// <summary>
    /// Gets a command that opens the dialog for sorting presets.
    /// </summary>
    public ReactiveCommand<Unit, Unit> OpenSortPresetsDialogCommand { get; }

    /// <summary>
    /// Gets a command that applies the current preset and opens it in the sandbox.
    /// </summary>
    public ReactiveCommand<Unit, Unit> TestInSandboxCommand { get; }

    /// <summary>
    /// Gets a command that handles template variable clicks.
    /// </summary>
    public ReactiveCommand<string, Unit> TemplateVariableClicked { get; }

    /// <summary>
    /// Gets or sets a value indicating whether there are unsaved changes.
    /// </summary>
    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        set => this.RaiseAndSetIfChanged(ref _hasUnsavedChanges, value);
    }

    /// <summary>
    /// Gets or sets the collection of ATIS presets.
    /// </summary>
    public ObservableCollection<AtisPreset>? Presets
    {
        get => _presets;
        set => this.RaiseAndSetIfChanged(ref _presets, value);
    }

    /// <summary>
    /// Gets or sets the contraction completion data.
    /// </summary>
    public List<ICompletionData> ContractionCompletionData
    {
        get => _contractionCompletionData;
        set => this.RaiseAndSetIfChanged(ref _contractionCompletionData, value);
    }

    /// <summary>
    /// Gets or sets the selected ATIS station.
    /// </summary>
    public AtisStation? SelectedStation
    {
        get => _selectedStation;
        set => this.RaiseAndSetIfChanged(ref _selectedStation, value);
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
            this.RaisePropertyChanged(nameof(IsDatisPresetSelected));
            UpdateDatisSubTab();
        }
    }

    /// <summary>
    /// Gets or sets the index of the selected sub-tab (0 = D-ATIS, 1 = Template).
    /// </summary>
    public int SelectedSubTabIndex
    {
        get => _selectedSubTabIndex;
        set => this.RaiseAndSetIfChanged(ref _selectedSubTabIndex, value);
    }

    /// <summary>
    /// Gets a value indicating whether the selected preset is the D-ATIS preset.
    /// </summary>
    public bool IsDatisPresetSelected =>
        string.Equals(SelectedPreset?.Name, "D-ATIS", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the view model for the D-ATIS settings shown when the D-ATIS preset is selected.
    /// </summary>
    public DatisReplacementsViewModel? DatisReplacementsViewModel { get; set; }

    /// <summary>
    /// Gets a value indicating whether the D-ATIS sub-tab is shown, which is the case for the D-ATIS preset
    /// unless it uses an external ATIS generator.
    /// </summary>
    public bool ShowDatisSubTab => IsDatisPresetSelected && !UseExternalAtisGenerator;

    /// <summary>
    /// Gets or sets a value indicating whether to use an external ATIS generator.
    /// </summary>
    public bool UseExternalAtisGenerator
    {
        get
        {
            return _useExternalAtisGenerator;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _useExternalAtisGenerator, value);
            _changeTracker.TrackChange(nameof(UseExternalAtisGenerator), value);
            UpdateDatisSubTab();
        }
    }

    /// <summary>
    /// Gets or sets the URL for generating the text ATIS string.
    /// </summary>
    public string ExternalGeneratorTextUrl
    {
        get
        {
            return _externalGeneratorTextUrl;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _externalGeneratorTextUrl, value);
            _changeTracker.TrackChange(nameof(ExternalGeneratorTextUrl), value);
        }
    }

    /// <summary>
    /// Gets or sets the URL for generating the voice ATIS string.
    /// </summary>
    public string ExternalGeneratorVoiceUrl
    {
        get
        {
            return _externalGeneratorVoiceUrl;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _externalGeneratorVoiceUrl, value);
            _changeTracker.TrackChange(nameof(ExternalGeneratorVoiceUrl), value);
        }
    }

    /// <summary>
    /// Gets or sets the external generator arrival runways.
    /// </summary>
    public string ExternalGeneratorArrivalRunways
    {
        get
        {
            return _externalGeneratorArrivalRunways;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _externalGeneratorArrivalRunways, value);
            _changeTracker.TrackChange(nameof(ExternalGeneratorArrivalRunways), value);
        }
    }

    /// <summary>
    /// Gets or sets the external generator departure runways.
    /// </summary>
    public string ExternalGeneratorDepartureRunways
    {
        get
        {
            return _externalGeneratorDepartureRunways;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _externalGeneratorDepartureRunways, value);
            _changeTracker.TrackChange(nameof(ExternalGeneratorDepartureRunways), value);
        }
    }

    /// <summary>
    /// Gets or sets the external generator approaches.
    /// </summary>
    public string ExternalGeneratorApproaches
    {
        get
        {
            return _externalGeneratorApproaches;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _externalGeneratorApproaches, value);
            _changeTracker.TrackChange(nameof(ExternalGeneratorApproaches), value);
        }
    }

    /// <summary>
    /// Gets or sets the arrival runways of the selected preset, e.g. <c>07L, 07R</c>.
    /// </summary>
    public string ArrivalRunways
    {
        get
        {
            return _arrivalRunways;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _arrivalRunways, value);
            _changeTracker.TrackChange(nameof(ArrivalRunways), value);
        }
    }

    /// <summary>
    /// Gets or sets the departure runways of the selected preset, e.g. <c>07L</c>.
    /// </summary>
    public string DepartureRunways
    {
        get
        {
            return _departureRunways;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _departureRunways, value);
            _changeTracker.TrackChange(nameof(DepartureRunways), value);
        }
    }

    /// <summary>
    /// Gets or sets the external generator remarks.
    /// </summary>
    public string ExternalGeneratorRemarks
    {
        get
        {
            return _externalGeneratorRemarks;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _externalGeneratorRemarks, value);
            _changeTracker.TrackChange(nameof(ExternalGeneratorRemarks), value);
        }
    }

    /// <summary>
    /// Gets or sets the ATIS template text document.
    /// </summary>
    public string AtisTemplateText
    {
        get
        {
            return _atisTemplateText;
        }

        set
        {
            this.RaiseAndSetIfChanged(ref _atisTemplateText, value);
            _changeTracker.TrackChange(nameof(AtisTemplateText), value);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> BuiltInContractions => _atisBuilder.BuiltInContractions;

    /// <summary>
    /// Gets the spoken form of a built-in template token for the selected station.
    /// </summary>
    /// <param name="token">The template token.</param>
    /// <returns>The spoken text, or null if no station is selected or the token could not be converted.</returns>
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

    /// <inheritdoc />
    public void Dispose()
    {
        _disposables.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Applies the configuration changes for the currently selected preset and updates the session profile if applicable.
    /// </summary>
    /// <param name="hasErrors">A value indicating whether there are errors.</param>
    /// <returns>A boolean value indicating whether the configuration was successfully applied.</returns>
    public bool ApplyConfig(out bool hasErrors)
    {
        if (SelectedPreset == null)
        {
            hasErrors = false;
            return false;
        }

        if (SelectedPreset.Template != AtisTemplateText)
        {
            SelectedPreset.Template = AtisTemplateText;
        }

        var arrival = string.Join(", ", ActiveRunways.Split(ArrivalRunways));
        var departure = string.Join(", ", ActiveRunways.Split(DepartureRunways));
        SelectedPreset.ArrivalRunways = arrival.Length == 0 ? null : arrival;
        SelectedPreset.DepartureRunways = departure.Length == 0 ? null : departure;

        if (SelectedPreset is { ExternalGenerator: not null })
        {
            if (SelectedPreset.ExternalGenerator.Enabled != UseExternalAtisGenerator)
            {
                SelectedPreset.ExternalGenerator.Enabled = UseExternalAtisGenerator;
            }

            if (SelectedPreset.ExternalGenerator.TextUrl != ExternalGeneratorTextUrl)
            {
                SelectedPreset.ExternalGenerator.TextUrl = ExternalGeneratorTextUrl;
            }

            if (SelectedPreset.ExternalGenerator.VoiceUrl != ExternalGeneratorVoiceUrl)
            {
                SelectedPreset.ExternalGenerator.VoiceUrl = ExternalGeneratorVoiceUrl;
            }

            if (SelectedPreset.ExternalGenerator.Arrival != ExternalGeneratorArrivalRunways)
            {
                SelectedPreset.ExternalGenerator.Arrival = ExternalGeneratorArrivalRunways;
            }

            if (SelectedPreset.ExternalGenerator.Departure != ExternalGeneratorDepartureRunways)
            {
                SelectedPreset.ExternalGenerator.Departure = ExternalGeneratorDepartureRunways;
            }

            if (SelectedPreset.ExternalGenerator.Approaches != ExternalGeneratorApproaches)
            {
                SelectedPreset.ExternalGenerator.Approaches = ExternalGeneratorApproaches;
            }

            if (SelectedPreset.ExternalGenerator.Remarks != ExternalGeneratorRemarks)
            {
                SelectedPreset.ExternalGenerator.Remarks = ExternalGeneratorRemarks;
            }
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

        if (SelectedStation != null)
        {
            EventBus.Instance.Publish(new StationPresetsChanged(SelectedStation.Id));
        }

        hasErrors = false;
        return _changeTracker.ApplyChangesIfNeeded();
    }

    private static void InsertTemplateVariable(IInputElement? focusedElement, string variable)
    {
        if (focusedElement is TemplateVariableTextBox focusedTextBox)
        {
            var caretIndex = focusedTextBox.CaretIndex;
            focusedTextBox.Text = focusedTextBox.Text?.Insert(focusedTextBox.CaretIndex, variable);
            focusedTextBox.CaretIndex = variable.Length + caretIndex;
        }

        if (focusedElement is TextArea focusedTextEditor)
        {
            var caretIndex = focusedTextEditor.Caret.Offset;
            focusedTextEditor.Document.Text =
                focusedTextEditor.Document.Text.Insert(focusedTextEditor.Caret.Offset, variable);
            focusedTextEditor.Caret.Offset = variable.Length + caretIndex;
        }
    }

    private void HandleTemplateVariableClicked(string? variable)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime ||
            lifetime.MainWindow is null)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(lifetime.MainWindow);
        var focusedElement = topLevel?.FocusManager?.GetFocusedElement();

        variable = variable?.Replace("__", "_") ?? string.Empty;

        if (variable.StartsWith("[QFE|", StringComparison.OrdinalIgnoreCase))
        {
            PromptForQfeElevation(lifetime.MainWindow, focusedElement);
            return;
        }

        InsertTemplateVariable(focusedElement, variable);
    }

    private void PromptForQfeElevation(Window owner, IInputElement? focusedElement)
    {
        var dialog = _windowFactory.CreateUserInputDialog();
        dialog.Topmost = owner.Topmost;
        if (dialog.DataContext is not UserInputDialogViewModel context)
        {
            return;
        }

        context.Title = "Threshold QFE";
        context.Prompt = "Runway threshold elevation (feet):";
        context.DialogResultChanged += (_, dialogResult) =>
        {
            if (dialogResult != DialogResult.Ok)
            {
                return;
            }

            context.ClearError();

            if (!int.TryParse(context.UserValue?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                    out var elevation))
            {
                context.SetError("Enter the elevation as a whole number of feet.");
                return;
            }

            InsertTemplateVariable(focusedElement, $"[QFE|{elevation}]");
        };

        dialog.ShowDialog(owner);
    }

    private void HandleTestInSandbox()
    {
        if (SelectedPreset == null)
            return;

        ApplyConfig(out var hasErrors);
        if (!hasErrors)
        {
            TestInSandboxRequested?.Invoke(SelectedPreset);
        }
    }

    private async Task HandleOpenSortPresetsDialog()
    {
        if (DialogOwner == null)
        {
            return;
        }

        if (SelectedStation == null)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (lifetime.MainWindow == null)
            {
                return;
            }

            var dialog = _windowFactory.CreateSortPresetsDialog();
            dialog.Topmost = lifetime.MainWindow.Topmost;
            if (dialog.DataContext is SortPresetsDialogViewModel context)
            {
                context.Presets = new ObservableCollection<AtisPreset>(SelectedStation.Presets);

                context.Presets.CollectionChanged += (_, _) =>
                {
                    var idx = 0;
                    SelectedStation.Presets.Clear();
                    foreach (var item in context.Presets)
                    {
                        item.Ordinal = ++idx;
                        SelectedStation.Presets.Add(item);
                    }

                    if (_sessionManager.CurrentProfile != null)
                    {
                        _profileRepository.Save(_sessionManager.CurrentProfile);
                    }

                    RefreshPresetList();
                };

                await dialog.ShowDialog((Window)DialogOwner);
            }
        }
    }

    private async Task HandleDeletePreset()
    {
        if (DialogOwner == null)
        {
            return;
        }

        if (SelectedStation != null && SelectedPreset != null)
        {
            if (await MessageBox.ShowDialog(
                    (Window)DialogOwner,
                    "Are you sure you want to delete the selected Preset? This action cannot be undone.",
                    "Confirm",
                    MessageBoxButton.YesNo,
                    MessageBoxIcon.Information) == MessageBoxResult.Yes)
            {
                SelectedStation.Presets.Remove(SelectedPreset);
                if (_sessionManager.CurrentProfile != null)
                {
                    _profileRepository.Save(_sessionManager.CurrentProfile);
                }

                RefreshPresetList();
            }
        }
    }

    private async Task HandleCopyPreset()
    {
        if (SelectedStation == null || SelectedPreset == null)
        {
            return;
        }

        if (DialogOwner == null)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (lifetime.MainWindow == null)
            {
                return;
            }

            var previousValue = SelectedPreset.Name;

            var dialog = _windowFactory.CreateUserInputDialog();
            dialog.Topmost = lifetime.MainWindow.Topmost;
            if (dialog.DataContext is UserInputDialogViewModel context)
            {
                context.Prompt = "Preset Name:";
                context.Title = "Copy Preset";
                context.UserValue = previousValue;
                context.ForceUppercase = true;
                context.DialogResultChanged += (_, dialogResult) =>
                {
                    if (dialogResult == DialogResult.Ok)
                    {
                        context.ClearError();

                        if (string.IsNullOrWhiteSpace(context.UserValue))
                        {
                            context.SetError("Preset name is required.");
                        }
                        else
                        {
                            if (SelectedStation.Presets.Any(x => x.Name == context.UserValue))
                            {
                                context.SetError(
                                    "Another preset already exists with that name. " +
                                    "Please choose a new name.");
                                return;
                            }

                            var copy = SelectedPreset.Clone();
                            copy.Ordinal = SelectedStation.Presets.Select(x => x.Ordinal).Max() + 1;
                            copy.Name = context.UserValue.Trim();
                            SelectedStation.Presets.Add(copy);
                            if (_sessionManager.CurrentProfile != null)
                            {
                                _profileRepository.Save(_sessionManager.CurrentProfile);
                            }

                            RefreshPresetList();
                            context.ClearError();
                        }
                    }
                };
            }

            await dialog.ShowDialog((Window)DialogOwner);
        }
    }

    private async Task HandleRenamePreset()
    {
        if (SelectedStation == null || SelectedPreset == null)
        {
            return;
        }

        if (DialogOwner == null)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (lifetime.MainWindow == null)
            {
                return;
            }

            var previousValue = SelectedPreset.Name;

            var dialog = _windowFactory.CreateUserInputDialog();
            dialog.Topmost = lifetime.MainWindow.Topmost;
            if (dialog.DataContext is UserInputDialogViewModel context)
            {
                context.Prompt = "Preset Name:";
                context.Title = "Rename Preset";
                context.UserValue = previousValue;
                context.ForceUppercase = true;
                context.DialogResultChanged += (_, dialogResult) =>
                {
                    if (dialogResult == DialogResult.Ok)
                    {
                        context.ClearError();

                        if (string.IsNullOrWhiteSpace(context.UserValue))
                        {
                            context.SetError("Preset name is required.");
                        }
                        else
                        {
                            if (SelectedStation.Presets.Any(x => x.Name == context.UserValue && x != SelectedPreset))
                            {
                                context.SetError(
                                    "Another preset already exists with that name. Please choose a new name.");
                                return;
                            }

                            SelectedPreset.Name = context.UserValue.Trim();
                            if (_sessionManager.CurrentProfile != null)
                            {
                                _profileRepository.Save(_sessionManager.CurrentProfile);
                            }

                            RefreshPresetList();

                            context.ClearError();
                        }
                    }
                };
            }

            await dialog.ShowDialog((Window)DialogOwner);
        }
    }

    private void HandleSelectedPresetChanged(AtisPreset? preset)
    {
        if (preset == null)
        {
            return;
        }

        _changeTracker.ResetChanges();

        SelectedPreset = preset;
        AtisTemplateText = SelectedPreset?.Template ?? string.Empty;
        ArrivalRunways = SelectedPreset?.ArrivalRunways ?? string.Empty;
        DepartureRunways = SelectedPreset?.DepartureRunways ?? string.Empty;

        if (SelectedPreset?.ExternalGenerator != null)
        {
            UseExternalAtisGenerator = SelectedPreset.ExternalGenerator.Enabled;
            ExternalGeneratorVoiceUrl = SelectedPreset.ExternalGenerator.VoiceUrl ?? "";
            ExternalGeneratorTextUrl = SelectedPreset.ExternalGenerator.TextUrl ?? "";
            ExternalGeneratorArrivalRunways = SelectedPreset.ExternalGenerator.Arrival ?? "";
            ExternalGeneratorDepartureRunways = SelectedPreset.ExternalGenerator.Departure ?? "";
            ExternalGeneratorApproaches = SelectedPreset.ExternalGenerator.Approaches ?? "";
            ExternalGeneratorRemarks = SelectedPreset.ExternalGenerator.Remarks ?? "";
        }
    }

    private async Task HandleNewPreset()
    {
        if (SelectedStation == null)
        {
            return;
        }

        if (DialogOwner == null)
        {
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            if (lifetime.MainWindow == null)
            {
                return;
            }

            var previousValue = string.Empty;

            var dialog = _windowFactory.CreateUserInputDialog();
            dialog.Topmost = lifetime.MainWindow.Topmost;
            if (dialog.DataContext is UserInputDialogViewModel context)
            {
                context.Prompt = "Preset Name:";
                context.Title = "New Preset";
                context.UserValue = previousValue;
                context.ForceUppercase = true;
                context.DialogResultChanged += (_, dialogResult) =>
                {
                    if (dialogResult == DialogResult.Ok)
                    {
                        context.ClearError();

                        if (string.IsNullOrWhiteSpace(context.UserValue))
                        {
                            context.SetError("Preset name is required.");
                        }
                        else
                        {
                            if (SelectedStation.Presets.Any(x => x.Name == context.UserValue))
                            {
                                context.SetError(
                                    "Another preset already exists with that name. Please choose a new name.");
                                return;
                            }

                            var preset = new AtisPreset
                            {
                                Ordinal = SelectedStation.Presets.Any()
                                    ? SelectedStation.Presets.Select(x => x.Ordinal).Max() + 1
                                    : 0,
                                Name = context.UserValue.Trim(),
                                Template = "[FACILITY] ATIS INFO [ATIS_CODE] [TIME]. [WX]. [ARPT_COND] [NOTAMS]",
                            };
                            SelectedStation.Presets.Add(preset);
                            if (_sessionManager.CurrentProfile != null)
                            {
                                _profileRepository.Save(_sessionManager.CurrentProfile);
                            }

                            RefreshPresetList();

                            context.ClearError();
                        }
                    }
                };
            }

            await dialog.ShowDialog((Window)DialogOwner);
        }
    }

    private void RefreshPresetList()
    {
        if (SelectedStation != null)
        {
            SelectedPreset = null;
            UseExternalAtisGenerator = false;
            AtisTemplateText = string.Empty;
            Presets = new ObservableCollection<AtisPreset>(SelectedStation.Presets);
            EventBus.Instance.Publish(new StationPresetsChanged(SelectedStation.Id));
            _changeTracker.ResetChanges();
        }
    }

    private void HandleUpdateProperties(AtisStation? station)
    {
        if (station == null)
        {
            return;
        }

        _changeTracker.ResetChanges();

        SelectedStation = station;
        Presets = new ObservableCollection<AtisPreset>(station.Presets);
        UseExternalAtisGenerator = false;
        AtisTemplateText = "";
        ArrivalRunways = "";
        DepartureRunways = "";
        ExternalGeneratorTextUrl = "";
        ExternalGeneratorArrivalRunways = "";
        ExternalGeneratorDepartureRunways = "";
        ExternalGeneratorApproaches = "";
        ExternalGeneratorRemarks = "";
        PopulateContractions();
    }

    private void PopulateContractions()
    {
        if (SelectedStation == null)
        {
            return;
        }

        ContractionCompletionData = [];
        foreach (var contraction in SelectedStation.Contractions.ToList())
        {
            if (contraction is { VariableName: not null, Voice: not null })
                ContractionCompletionData.Add(new AutoCompletionData(contraction.VariableName, contraction.Voice));
        }
    }

    private void UpdateDatisSubTab()
    {
        this.RaisePropertyChanged(nameof(ShowDatisSubTab));

        // Open on the D-ATIS sub-tab when it's available, otherwise on Template.
        SelectedSubTabIndex = ShowDatisSubTab ? 0 : 1;
    }
}
