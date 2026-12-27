// <copyright file="HighlightedTextBlock.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Vatsim.Vatis.Ui.Controls;

/// <summary>
/// Represents a text block that marks the portions of its text matching one or more space-separated search terms with
/// the accent colour, used by the searchable combo box drop-down to show why an item matched.
/// </summary>
public class HighlightedTextBlock : TextBlock
{
    /// <summary>
    /// Defines the <see cref="SearchQuery"/> property.
    /// </summary>
    public static readonly StyledProperty<string> SearchQueryProperty =
        AvaloniaProperty.Register<HighlightedTextBlock, string>(nameof(SearchQuery), string.Empty);

    /// <summary>
    /// Defines the <see cref="SourceText"/> property.
    /// </summary>
    public static readonly StyledProperty<string> SourceTextProperty =
        AvaloniaProperty.Register<HighlightedTextBlock, string>(nameof(SourceText), string.Empty);

    private static readonly IBrush s_highlightBrush = new SolidColorBrush(Color.Parse("#FCBA03"));

    /// <summary>
    /// Initializes static members of the <see cref="HighlightedTextBlock"/> class.
    /// </summary>
    static HighlightedTextBlock()
    {
        SourceTextProperty.Changed.AddClassHandler<HighlightedTextBlock>((c, _) => c.Rebuild());
        SearchQueryProperty.Changed.AddClassHandler<HighlightedTextBlock>((c, _) => c.Rebuild());
    }

    /// <summary>
    /// Gets or sets the text whose matches are highlighted. The base <see cref="TextBlock.Text"/> is deliberately
    /// left alone: once it has a value, clearing the inlines and adding a single run leaves the run duplicated.
    /// </summary>
    public string SourceText
    {
        get => GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    /// <summary>
    /// Gets or sets the search terms whose matches are highlighted in the text.
    /// </summary>
    public string SearchQuery
    {
        get => GetValue(SearchQueryProperty);
        set => SetValue(SearchQueryProperty, value);
    }

    private static IEnumerable<(int Start, int End)> MergeRanges(List<(int Start, int End)> ranges)
    {
        int? pendingStart = null;
        var pendingEnd = -1;
        foreach (var range in ranges.OrderBy(x => x.Start).ThenBy(x => x.End))
        {
            if (pendingStart == null)
            {
                pendingStart = range.Start;
                pendingEnd = range.End;
            }
            else if (range.Start <= pendingEnd)
            {
                // Overlapping or adjacent matches merge into a single highlighted run.
                pendingEnd = Math.Max(pendingEnd, range.End);
            }
            else
            {
                yield return (pendingStart.Value, pendingEnd);
                pendingStart = range.Start;
                pendingEnd = range.End;
            }
        }

        if (pendingStart != null)
        {
            yield return (pendingStart.Value, pendingEnd);
        }
    }

    private void Rebuild()
    {
        var text = SourceText ?? string.Empty;
        var terms = (SearchQuery ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var inlines = Inlines!;
        inlines.Clear();
        if (text.Length == 0)
        {
            return;
        }

        if (terms.Length == 0)
        {
            inlines.Add(new Run(text));
            return;
        }

        var lower = text.ToLowerInvariant();
        var ranges = new List<(int Start, int End)>();
        foreach (var term in terms)
        {
            var needle = term.ToLowerInvariant();
            for (var index = lower.IndexOf(needle, StringComparison.Ordinal);
                 index >= 0;
                 index = lower.IndexOf(needle, index + needle.Length, StringComparison.Ordinal))
            {
                ranges.Add((index, index + needle.Length));
            }
        }

        var position = 0;
        foreach (var (start, end) in MergeRanges(ranges))
        {
            if (start > position)
            {
                inlines.Add(new Run(text[position..start]));
            }

            inlines.Add(new Run(text[start..end]) { Foreground = s_highlightBrush });
            position = end;
        }

        if (position < text.Length)
        {
            inlines.Add(new Run(text[position..]));
        }
    }
}
