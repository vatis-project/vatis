// <copyright file="ListBoxScrollToSelectedItemBehavior.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using Avalonia.Controls;
using Avalonia.Xaml.Interactivity;

namespace Vatsim.Vatis.Ui.Behaviors;

/// <summary>
/// Behavior that automatically scrolls a <see cref="ListBox"/> to ensure the selected item is visible.
/// </summary>
public class ListBoxScrollToSelectedItemBehavior : Behavior<ListBox>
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
            // Only scroll when the selection moves to a different row, so repeated selection-changed
            // events for the same row do not fight the user's wheel.
            if (!ReferenceEquals(item, _lastScrolledIntoView))
            {
                _lastScrolledIntoView = item;
                AssociatedObject.ScrollIntoView(item);
            }
        }
        else
        {
            _lastScrolledIntoView = null;
        }
    }
}
