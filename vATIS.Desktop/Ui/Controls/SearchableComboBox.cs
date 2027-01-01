// <copyright file="SearchableComboBox.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Vatsim.Vatis.Ui.Controls;

/// <summary>
/// Represents a ComboBox that filters its items through a search field pinned to the top of the drop-down popup. The
/// search query is independent of the selection: typing only narrows the list, and the selection changes only when an
/// item is chosen with the keyboard or the pointer.
/// </summary>
public class SearchableComboBox : NonNavigableComboBox
{
    /// <summary>
    /// Defines the <see cref="SearchQuery"/> property.
    /// </summary>
    public static readonly StyledProperty<string> SearchQueryProperty =
        AvaloniaProperty.Register<SearchableComboBox, string>(nameof(SearchQuery), string.Empty);

    /// <summary>
    /// Defines the <see cref="HasNoMatches"/> property.
    /// </summary>
    public static readonly StyledProperty<bool> HasNoMatchesProperty =
        AvaloniaProperty.Register<SearchableComboBox, bool>(nameof(HasNoMatches));

    /// <summary>
    /// Defines the <see cref="HasSearchText"/> property.
    /// </summary>
    public static readonly StyledProperty<bool> HasSearchTextProperty =
        AvaloniaProperty.Register<SearchableComboBox, bool>(nameof(HasSearchText));

    /// <summary>
    /// Defines the <see cref="SearchPlaceholder"/> property.
    /// </summary>
    public static readonly StyledProperty<string> SearchPlaceholderProperty =
        AvaloniaProperty.Register<SearchableComboBox, string>(nameof(SearchPlaceholder), "Search...");

    private IEnumerable? _sourceItems;
    private INotifyCollectionChanged? _sourceNotifier;
    private TextBox? _searchBox;
    private Border? _searchHost;
    private Button? _clearButton;
    private TextBlock? _noMatches;
    private ScrollViewer? _popupScroll;
    private List<object> _matches = [];
    private bool _filterActive;
    private int _highlightIndex = -1;
    private int _hoverIndex = -1;

    /// <summary>
    /// Initializes static members of the <see cref="SearchableComboBox"/> class.
    /// </summary>
    static SearchableComboBox()
    {
        ItemsControl.ItemsSourceProperty.Changed.AddClassHandler<SearchableComboBox>(OnItemsSourceChanged);
        IsDropDownOpenProperty.Changed.AddClassHandler<SearchableComboBox>(OnIsDropDownOpenChanged);
        SearchQueryProperty.Changed.AddClassHandler<SearchableComboBox>((c, _) =>
        {
            c.ApplyFilter();
            c.SyncSearchBox();
        });
        HasNoMatchesProperty.Changed.AddClassHandler<SearchableComboBox>((c, e) => c.UpdateParts());
        HasSearchTextProperty.Changed.AddClassHandler<SearchableComboBox>((c, e) => c.UpdateParts());
        SearchPlaceholderProperty.Changed.AddClassHandler<SearchableComboBox>((c, e) => c.UpdateParts());
    }

    /// <summary>
    /// Gets or sets the text typed into the drop-down search field. Each space-separated term must appear in an item's
    /// text, in any order and regardless of case, for the item to stay in the list.
    /// </summary>
    public string SearchQuery
    {
        get => GetValue(SearchQueryProperty);
        set => SetValue(SearchQueryProperty, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether a search is active but no item matches it, which shows the empty-list message.
    /// </summary>
    public bool HasNoMatches
    {
        get => GetValue(HasNoMatchesProperty);
        set => SetValue(HasNoMatchesProperty, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the search field holds text, which shows its clear button.
    /// </summary>
    public bool HasSearchText
    {
        get => GetValue(HasSearchTextProperty);
        set => SetValue(HasSearchTextProperty, value);
    }

    /// <summary>
    /// Gets or sets the placeholder shown in the search field while it is empty.
    /// </summary>
    public string SearchPlaceholder
    {
        get => GetValue(SearchPlaceholderProperty);
        set => SetValue(SearchPlaceholderProperty, value);
    }

    /// <summary>
    /// Gets or sets the function that extracts the searchable text of an item. Defaults to <see cref="object.ToString"/>.
    /// </summary>
    public Func<object, string>? ItemTextSelector { get; set; }

    /// <summary>
    /// Gets the items that match the current search query, in list order.
    /// </summary>
    public IReadOnlyList<object> Matches => _matches;

    /// <inheritdoc/>
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        _searchBox = e.NameScope.Find<TextBox>("PART_SearchBox");
        _searchHost = e.NameScope.Find<Border>("SearchHost");
        _clearButton = e.NameScope.Find<Button>("ClearSearch");
        _noMatches = e.NameScope.Find<TextBlock>("NoMatches");
        _popupScroll = e.NameScope.Find<ScrollViewer>("PopupScroll");
        if (_popupScroll != null)
        {
            // The mouse taking over the list drops the keyboard highlight with it and leaves the hovered row as the
            // starting point for the next arrow press.
            _popupScroll.AddHandler(PointerMovedEvent, OnPopupPointerMoved, RoutingStrategies.Bubble);
        }

        if (_clearButton != null)
        {
            // Clicking the button moves focus off the field, so it is handed back after the query is cleared.
            _clearButton.Click += (_, _) =>
            {
                SearchQuery = string.Empty;
                _searchBox?.Focus();
            };
        }

        if (_searchBox != null)
        {
            // TextChanged only covers typed text, so the property itself is observed to catch every change.
            _searchBox.GetObservable(TextBox.TextProperty).Subscribe(
                text => SearchQuery = text ?? string.Empty);

            // The first navigation key can be swallowed by the text box, so it is handled on the box itself.
            _searchBox.KeyDown += (_, e) =>
            {
                if (!IsDropDownOpen)
                {
                    return;
                }

                // Space is inserted here rather than left to the platform: marking the key handled stops the
                // combo box's own space handling from closing the drop-down, and the character is placed at the caret.
                if (e.Key == Key.Space)
                {
                    var text = _searchBox.Text ?? string.Empty;
                    var caret = Math.Min(_searchBox.CaretIndex, text.Length);
                    _searchBox.Text = text.Insert(caret, " ");
                    _searchBox.CaretIndex = caret + 1;
                    e.Handled = true;
                    return;
                }

                if (e.Key is Key.Up or Key.Down or Key.Enter or Key.Return or Key.Escape)
                {
                    HandleDropDownKeyDown(e);
                }
            };
        }

        UpdateParts();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // While the list is open the search field owns the keyboard, so the navigation keys are handled here instead of
        // letting the base control move the selection on every arrow press.
        if (IsDropDownOpen && e.Key is Key.Up or Key.Down or Key.Enter or Key.Return or Key.Escape)
        {
            HandleDropDownKeyDown(e);
            if (e.Handled)
            {
                return;
            }
        }

        // Space typed into the search field must not reach the combo box's own space handling, which would
        // close the drop-down; swallowing it here keeps the text box's own insertion untouched.
        if (IsDropDownOpen && e.Key == Key.Space)
        {
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private static void OnItemsSourceChanged(SearchableComboBox comboBox, AvaloniaPropertyChangedEventArgs e)
    {
        comboBox._sourceNotifier?.CollectionChanged -= comboBox.OnSourceCollectionChanged;
        comboBox._sourceItems = e.NewValue as IEnumerable;
        comboBox._sourceNotifier = comboBox._sourceItems as INotifyCollectionChanged;
        comboBox._sourceNotifier?.CollectionChanged += comboBox.OnSourceCollectionChanged;
        comboBox.ApplyFilter();
    }

    private static void OnIsDropDownOpenChanged(SearchableComboBox comboBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // Every opening starts from the full list with the search field focused.
            comboBox.SearchQuery = string.Empty;
            Dispatcher.UIThread.Post(
                () =>
                {
                    comboBox._searchBox?.Focus();
                    comboBox.ApplyVisibility();
                    comboBox.UpdateSearchVisibility();
                },
                DispatcherPriority.Loaded);

            // A second, lower-priority pass reclaims focus if the popup or the list took it first.
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (comboBox._searchBox != null && !comboBox._searchBox.IsFocused)
                    {
                        comboBox._searchBox.Focus();
                    }
                },
                DispatcherPriority.Background);
        }
        else
        {
            comboBox.ClearHighlight();
            comboBox._hoverIndex = -1;
            comboBox.SearchQuery = string.Empty;
        }
    }

    private static string[] SplitTerms(string query)
    {
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    // The shared popup template hides its search parts by default; this control is what reveals them.
    private void UpdateParts()
    {
        SyncSearchBox();

        if (_searchBox != null)
        {
            _searchBox.PlaceholderText = SearchPlaceholder;
        }

        if (_clearButton != null)
        {
            _clearButton.IsVisible = HasSearchText;
        }

        if (_noMatches != null)
        {
            _noMatches.IsVisible = HasNoMatches;
        }
    }

    private void SyncSearchBox()
    {
        if (_searchBox != null && _searchBox.Text != SearchQuery)
        {
            _searchBox.Text = SearchQuery;
        }
    }

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ApplyFilter();
        UpdateSearchVisibility();
    }

    // The search field only earns its space when the list actually scrolls; a list that fits needs no filtering.
    private void UpdateSearchVisibility()
    {
        if (_searchHost != null)
        {
            _searchHost.IsVisible = _popupScroll != null &&
                                    _popupScroll.Extent.Height > _popupScroll.Viewport.Height + 1;
        }
    }

    private void HandleDropDownKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up:
                MoveHighlight(-1);
                e.Handled = true;
                break;
            case Key.Down:
                MoveHighlight(1);
                e.Handled = true;
                break;
            case Key.Enter or Key.Return:
                if (_highlightIndex >= 0 && _highlightIndex < _matches.Count)
                {
                    SelectedItem = _matches[_highlightIndex];
                    IsDropDownOpen = false;
                }

                e.Handled = true;
                break;
            case Key.Escape:
                IsDropDownOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void MoveHighlight(int delta)
    {
        var count = _matches.Count;
        if (count == 0)
        {
            return;
        }

        // ClearHighlight resets the index, so the previous position is taken before it runs. With no highlight yet,
        // navigation starts from the row the mouse was hovering, falling back to the selected item when it is part
        // of the filtered list.
        var previous = _highlightIndex;
        if (previous < 0)
        {
            previous = _hoverIndex >= 0
                ? _hoverIndex
                : SelectedItem != null ? _matches.IndexOf(SelectedItem) : -1;
        }

        ClearHighlight();
        _highlightIndex = previous < 0
            ? delta < 0 ? count - 1 : 0
            : (previous + delta + count) % count;

        if (ContainerFromIndex(Items.IndexOf(_matches[_highlightIndex])) is { } container)
        {
            container.Classes.Add("highlight");

            // The keyboard highlight owns the shading until the mouse moves again; the style set gates the pointer
            // hover on this class so the two never light the same list at once.
            Classes.Add("kbd-nav");
            container.BringIntoView();
        }
    }

    private void OnPopupPointerMoved(object? sender, PointerEventArgs e)
    {
        ClearHighlight();
        _hoverIndex = HoverIndex(e.Source as Visual);
    }

    // Walks up from the hovered element to the list row it belongs to; rows outside the visible list never highlight.
    private int HoverIndex(Visual? source)
    {
        for (var current = source; current != null && !ReferenceEquals(current, _popupScroll); current = current.GetVisualParent())
        {
            if (current is ComboBoxItem { IsVisible: true } item)
            {
                return Items.IndexOf(item.DataContext);
            }
        }

        return -1;
    }

    private void ClearHighlight()
    {
        if (_highlightIndex >= 0 && ContainerFromIndex(Items.IndexOf(_matches[_highlightIndex])) is { } container)
        {
            container.Classes.Remove("highlight");
        }

        Classes.Remove("kbd-nav");
        _highlightIndex = -1;
    }

    private void ApplyFilter()
    {
        // The old highlight and hover belong to the previous match list, so both are dropped before it is rebuilt.
        ClearHighlight();
        _hoverIndex = -1;

        var terms = SplitTerms(SearchQuery);
        var source = _sourceItems as IEnumerable<object> ?? Enumerable.Empty<object>();
        _matches = terms.Length == 0
            ? source.ToList()
            : source.Where(item => ItemMatches(item, terms)).ToList();

        HasNoMatches = terms.Length > 0 && _matches.Count == 0;
        HasSearchText = SearchQuery.Length > 0;
        _filterActive = terms.Length > 0;

        // The list keeps every item and hides the ones that do not match, so the selection and the value shown in the
        // closed box survive the search.
        ApplyVisibility();
        UpdateHighlights();
    }

    // The rows live in the popup's own visual root, so they cannot reach the query through an ancestor binding; the
    // control hands it to each row as it filters.
    private void UpdateHighlights()
    {
        for (var index = 0; index < Items.Count; index++)
        {
            if (ContainerFromIndex(index) is not { } container)
            {
                continue;
            }

            foreach (var block in container.GetVisualDescendants().OfType<HighlightedTextBlock>())
            {
                block.SearchQuery = SearchQuery;
            }
        }
    }

    private void ApplyVisibility()
    {
        var matching = _filterActive ? new HashSet<object>(_matches) : null;
        for (var index = 0; index < Items.Count; index++)
        {
            if (ContainerFromIndex(index) is { } container)
            {
                container.IsVisible = matching == null || matching.Contains(Items[index]!);
            }
        }
    }

    private bool ItemMatches(object item, string[] terms)
    {
        var text = ItemTextSelector?.Invoke(item) ?? item.ToString() ?? string.Empty;
        return terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}
