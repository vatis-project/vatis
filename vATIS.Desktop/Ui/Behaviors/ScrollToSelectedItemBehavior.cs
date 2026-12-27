// <copyright file="ScrollToSelectedItemBehavior.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using Avalonia.Controls;
using Avalonia.Xaml.Interactivity;

namespace Vatsim.Vatis.Ui.Behaviors;

/// <summary>
/// Behavior that automatically scrolls a <see cref="DataGrid"/> to ensure the selected item is visible.
/// </summary>
public class ScrollToSelectedItemBehavior : Behavior<DataGrid>
{
    private object? _lastScrolledIntoView;

    /// <inheritdoc />
    protected override void OnAttached()
    {
        base.OnAttached();

        if (AssociatedObject != null)
        {
            AssociatedObject.SelectionChanged += OnSelectionChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnDetaching()
    {
        if (AssociatedObject != null)
        {
            AssociatedObject.SelectionChanged -= OnSelectionChanged;
        }

        base.OnDetaching();
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (AssociatedObject?.SelectedItem is { } item)
        {
            // The grid re-raises SelectionChanged while it recycles rows during scrolling. Scrolling
            // back to the same row on each of those re-fires fights the user's wheel and makes the
            // list stick and jitter, so only scroll when the selection moves to a different row.
            if (!ReferenceEquals(item, _lastScrolledIntoView))
            {
                _lastScrolledIntoView = item;
                AssociatedObject.ScrollIntoView(item, null);
            }
        }
        else
        {
            _lastScrolledIntoView = null;
        }
    }
}
