// <copyright file="SearchableComboBoxTests.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Vatsim.Vatis.Profiles.Models;
using Vatsim.Vatis.Ui.Controls;
using Xunit;

namespace Vatsim.Vatis.Tests.Ui;

/// <summary>
/// Tests the filtering, selection and highlight behaviour of the searchable preset combo box.
/// </summary>
public class SearchableComboBoxTests
{
    private static ObservableCollection<AtisPreset> Presets()
    {
        return
        [
            new AtisPreset { Name = "WEST - INST AND VISUAL" },
            new AtisPreset { Name = "WEST - SIMUL INST" },
            new AtisPreset { Name = "EAST - SIMUL INST AND VISUAL" },
            new AtisPreset { Name = "EAST - SIMUL INST" },
            new AtisPreset { Name = "NORTH - VFR" },
        ];
    }

    private static SearchableComboBox CreateCombo()
    {
        var combo = new SearchableComboBox
        {
            ItemTextSelector = item => (item as AtisPreset)?.Name ?? string.Empty,
        };
        combo.ItemsSource = Presets();
        return combo;
    }

    [Fact]
    public void EmptyQueryKeepsAllPresets()
    {
        UiThread.Run(() =>
        {
            var combo = CreateCombo();

            Assert.Equal(5, combo.Matches.Count);
        });
    }

    [Fact]
    public void QueryFiltersCaseInsensitivelyAndPreservesOrder()
    {
        UiThread.Run(() =>
        {
            var combo = CreateCombo();

            combo.SearchQuery = "sim";

            Assert.Equal(
                ["WEST - SIMUL INST", "EAST - SIMUL INST AND VISUAL", "EAST - SIMUL INST"],
                combo.Matches.Cast<AtisPreset>().Select(x => x.Name!).ToArray());
        });
    }

    [Fact]
    public void MultipleTermsMatchInAnyOrder()
    {
        UiThread.Run(() =>
        {
            var combo = CreateCombo();

            combo.SearchQuery = "06 36R";
            Assert.Empty(combo.Matches);

            combo.SearchQuery = "EAST sim";
            Assert.Equal(
                ["EAST - SIMUL INST AND VISUAL", "EAST - SIMUL INST"],
                combo.Matches.Cast<AtisPreset>().Select(x => x.Name!).ToArray());
        });
    }

    [Fact]
    public void RunwayPairsMatchBothIdentifiers()
    {
        UiThread.Run(() =>
        {
            var combo = new SearchableComboBox
            {
                ItemTextSelector = item => (item as AtisPreset)?.Name ?? string.Empty,
            };
            combo.ItemsSource = new[]
            {
                new AtisPreset { Name = "27/36L - ILS" },
                new AtisPreset { Name = "LAND 27 START 36L" },
                new AtisPreset { Name = "27/09 - VISUAL" },
                new AtisPreset { Name = "36L - ILS" },
            };

            combo.SearchQuery = "27 36L";

            Assert.Equal(
                ["27/36L - ILS", "LAND 27 START 36L"],
                combo.Matches.Cast<AtisPreset>().Select(x => x.Name!).ToArray());
        });
    }

    [Fact]
    public void ClearingQueryRestoresTheFullList()
    {
        UiThread.Run(() =>
        {
            var combo = CreateCombo();
            combo.SearchQuery = "sim";

            combo.SearchQuery = string.Empty;

            Assert.Equal(5, combo.Matches.Count);
            Assert.False(combo.HasNoMatches);
        });
    }

    [Fact]
    public void NonMatchingQueryFlagsTheEmptyList()
    {
        UiThread.Run(() =>
        {
            var combo = CreateCombo();

            combo.SearchQuery = "KLAX";

            Assert.True(combo.HasNoMatches);
            Assert.True(combo.HasSearchText);
            Assert.Empty(combo.Matches);
        });
    }

    [Fact]
    public void FilteringNeverChangesTheSelection()
    {
        UiThread.Run(() =>
        {
            var combo = CreateCombo();
            var selected = combo.ItemsSource!.Cast<AtisPreset>().First();
            combo.SelectedItem = selected;

            combo.SearchQuery = "north";

            Assert.Same(selected, combo.SelectedItem);

            combo.SearchQuery = string.Empty;

            Assert.Same(selected, combo.SelectedItem);
        });
    }

    [Fact]
    public void HighlightMarksMatchedSegments()
    {
        UiThread.Run(() =>
        {
            var block = new HighlightedTextBlock { SourceText = "WEST - SIMUL INST" };

            block.SearchQuery = "sim";

            var runs = block.Inlines!.OfType<Run>().ToArray();
            Assert.Equal(3, runs.Length);
            Assert.Equal("WEST - ", runs[0].Text);
            Assert.Equal("SIM", runs[1].Text);
            Assert.Equal("UL INST", runs[2].Text);
            Assert.IsType<SolidColorBrush>(runs[1].Foreground);
            Assert.NotSame(runs[1].Foreground, runs[0].Foreground);
        });
    }

    [Fact]
    public void HighlightMergesOverlappingTerms()
    {
        UiThread.Run(() =>
        {
            var block = new HighlightedTextBlock { SourceText = "AAAA" };

            block.SearchQuery = "AA A";

            var runs = block.Inlines!.OfType<Run>().ToArray();
            Assert.Single(runs);
            Assert.Equal("AAAA", runs[0].Text);
        });
    }
}