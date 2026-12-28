using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class DialogsView : UserControl
{
    private const double CompactBreakpoint = 900;
    private static readonly Thickness DesktopCardPadding = new(24, 22, 24, 18);
    private static readonly Thickness CompactCardPadding = new(18, 16, 18, 14);

    private MainViewModel? _vm;

    public DialogsView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateCardSizes();
    }

    private void UpdateCardSizes()
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        var compact = Bounds.Width < CompactBreakpoint;
        var cardWidth = compact ? Math.Max(0, Bounds.Width - 32) : 0;
        var cardMaxHeight = compact ? Math.Max(0, Bounds.Height - 32) : 0;

        DateFooterDesktop.IsVisible = !compact;
        DateFooterCompact.IsVisible = compact;

        foreach (var (card, desktopWidth) in new[]
        {
            (ListEditorCard, 460d),
            (SmartAppearanceCard, 460d),
            (DateDialogCard, 460d),
            (RepeatCard, 440d),
            (ConfirmCard, 420d),
            (AboutCard, 420d)
        })
        {
            card.Width = compact ? cardWidth : desktopWidth;

            if (compact)
            {
                card.MaxHeight = cardMaxHeight;
                card.Padding = CompactCardPadding;
                card.CornerRadius = new CornerRadius(12);
            }
            else
            {
                card.ClearValue(Layoutable.MaxHeightProperty);
                card.Padding = DesktopCardPadding;
                card.CornerRadius = new CornerRadius(8);
            }
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
        {
            _vm.ListEditorDialog.PropertyChanged -= OnListEditorChanged;
            _vm.SmartAppearanceDialog.PropertyChanged -= OnSmartAppearanceChanged;
            _vm.ConfirmDialog.PropertyChanged -= OnConfirmChanged;
            _vm.AboutDialog.PropertyChanged -= OnAboutChanged;
            _vm.RepeatDialog.PropertyChanged -= OnRepeatChanged;
            _vm.DateDialog.PropertyChanged -= OnDateDialogChanged;
        }

        _vm = DataContext as MainViewModel;

        if (_vm is not null)
        {
            _vm.ListEditorDialog.PropertyChanged += OnListEditorChanged;
            _vm.SmartAppearanceDialog.PropertyChanged += OnSmartAppearanceChanged;
            _vm.ConfirmDialog.PropertyChanged += OnConfirmChanged;
            _vm.AboutDialog.PropertyChanged += OnAboutChanged;
            _vm.RepeatDialog.PropertyChanged += OnRepeatChanged;
            _vm.DateDialog.PropertyChanged += OnDateDialogChanged;
        }
    }

    private void OnDateDialogChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DatePickerDialogViewModel.IsOpen) && _vm?.DateDialog.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() =>
            {
                var target = _vm.DateDialog.IsReminderMode ? ReminderCalendar : DueCalendar;
                target?.Focus();
            });
        }
    }

    private void OnListEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ListEditorDialogViewModel.IsOpen) && _vm?.ListEditorDialog.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() =>
            {
                ListNameBox?.Focus();
                ListNameBox?.SelectAll();
            });
        }
    }

    private void OnSmartAppearanceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SmartListAppearanceDialogViewModel.IsOpen) && _vm?.SmartAppearanceDialog.IsOpen == true)
            Dispatcher.UIThread.Post(() => this.Focus());
    }

    private void OnConfirmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConfirmDialogViewModel.IsOpen) && _vm?.ConfirmDialog.IsOpen == true)
            Dispatcher.UIThread.Post(() => ConfirmCancelButton?.Focus());
    }

    private void OnRepeatChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepeatDialogViewModel.IsOpen) && _vm?.RepeatDialog.IsOpen == true)
            Dispatcher.UIThread.Post(() => RepeatSaveButton?.Focus());
    }

    private void OnAboutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AboutDialogViewModel.IsOpen) && _vm?.AboutDialog.IsOpen == true)
            Dispatcher.UIThread.Post(() => AboutCloseButton?.Focus());
    }

    private async void ChooseSmartBackground_Click(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || !storage.CanOpen)
            return;

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a smart list background picture",
                AllowMultiple = false
            });
            if (files.Count == 0)
                return;

            await using var stream = await files[0].OpenReadAsync();
            await _vm.SmartAppearanceDialog.SetBackgroundFromStreamAsync(files[0].Name, stream);
        }
        catch
        {
            return;
        }
    }

    private async void ChooseBackground_Click(object? sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || !storage.CanOpen)
            return;

        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a background picture",
                AllowMultiple = false
            });
        }
        catch
        {
            return;
        }

        if (files.Count == 0)
            return;

        try
        {
            await using var stream = await files[0].OpenReadAsync();
            await _vm.ListEditorDialog.SetBackgroundFromStreamAsync(files[0].Name, stream);
        }
        catch
        {
            return;
        }
    }

    private void ListNameBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null || e.Key != Key.Enter)
            return;

        if (_vm.ListEditorDialog.SaveCommand.CanExecute(null))
            _vm.ListEditorDialog.SaveCommand.Execute(null);
        e.Handled = true;
    }

    private void Scrim_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Only clicks on the dark backdrop close the dialog; clicks inside the card bubble up with another source.
        if (!ReferenceEquals(e.Source, sender))
            return;

        if (sender is Control { Tag: IDialogViewModel dialog })
        {
            dialog.Close();
            e.Handled = true;
        }
    }

    private void Dialog_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        if (sender is Control { Tag: IDialogViewModel dialog })
        {
            dialog.Close();
            e.Handled = true;
        }
    }
}
