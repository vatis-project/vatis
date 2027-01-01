// <copyright file="ListBoxSelectedItemsBehavior.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Xaml.Interactivity;

namespace Vatsim.Vatis.Ui.Behaviors;

/// <summary>
/// Copies the selected rows of a <see cref="ListBox"/> into a list whenever the selection changes, since the list's
/// own <see cref="ListBox.SelectedItems"/> cannot be bound.
/// </summary>
public class ListBoxSelectedItemsBehavior : Behavior<ListBox>
{
    /// <summary>
    /// Defines the <see cref="SelectedItems"/> property.
    /// </summary>
    public static readonly StyledProperty<IList?> SelectedItemsProperty =
        AvaloniaProperty.Register<ListBoxSelectedItemsBehavior, IList?>(nameof(SelectedItems));

    /// <summary>
    /// Gets or sets the list that receives the selected rows.
    /// </summary>
    public IList? SelectedItems
    {
        get => GetValue(SelectedItemsProperty);
        set => SetValue(SelectedItemsProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnAttached()
    {
        base.OnAttached();

        if (AssociatedObject != null)
        {
            AssociatedObject.SelectionChanged += OnSelectionChanged;
        }
    }

    /// <inheritdoc/>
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
        var target = SelectedItems;
        var list = AssociatedObject as ListBox;
        var selected = list?.SelectedItems;
        if (target == null || selected == null)
        {
            return;
        }

        target.Clear();
        foreach (var item in selected)
        {
            target.Add(item);
        }
    }
}
