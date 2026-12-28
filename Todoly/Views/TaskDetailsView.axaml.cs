using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class TaskDetailsView : UserControl
{
    private TaskItemViewModel? _vm;

    public TaskDetailsView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
            _vm.PropertyChanged -= OnVmPropertyChanged;

        _vm = DataContext as TaskItemViewModel;

        if (_vm is not null)
            _vm.PropertyChanged += OnVmPropertyChanged;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TaskItemViewModel.IsAddingStep))
        {
            if (_vm is { IsAddingStep: true })
            {
                Dispatcher.UIThread.Post(() =>
                {
                    var box = this.FindControl<TextBox>("NewStepBox");
                    box?.Focus();
                }, DispatcherPriority.Input);
            }
        }
    }

    private void NewStepBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null)
            return;

        if (e.Key == Key.Enter)
        {
            _vm.AddStepCommand.Execute(null);
            e.Handled = true;

            // Keep the keyboard in the new-step box so several steps can be typed in a row.
            if (sender is TextBox box)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_vm is { IsAddingStep: true })
                    {
                        box.Focus();
                        box.CaretIndex = box.Text?.Length ?? 0;
                    }
                }, DispatcherPriority.Input);
            }
        }
        else if (e.Key == Key.Escape)
        {
            _vm.CancelAddStepCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void MoveToList_Click(object? sender, RoutedEventArgs e)
    {
        var task = _vm;
        if (task is null || sender is not Control target)
            return;

        var main = this.FindAncestorOfType<MainView>()?.DataContext as MainViewModel
                   ?? TopLevel.GetTopLevel(this)?.DataContext as MainViewModel;
        if (main is null)
            return;

        var flyout = new MenuFlyout();
        flyout.FlyoutPresenterClasses.Add("modernMenuPresenter");

        var targets = main.AllLists.Where(list => !ReferenceEquals(list, task.OwnerList)).ToList();
        if (targets.Count == 0)
        {
            flyout.Items.Add(new MenuItem { Header = "No other lists", IsEnabled = false });
        }
        else
        {
            foreach (var list in targets)
            {
                var item = new MenuItem { Header = list.Name };
                item.Click += (_, _) => main.MoveTaskToList(task, list);
                flyout.Items.Add(item);
            }
        }

        flyout.ShowAt(target);
    }

    private async void AddFile_Click(object? sender, RoutedEventArgs e)
    {
        var vm = _vm;
        if (vm is null)
            return;

        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || !storage.CanOpen)
        {
            vm.AddAttachments(new[] { ("Attachment.txt", "18 KB") });
            return;
        }

        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Add files",
                AllowMultiple = true
            });
        }
        catch
        {
            return;
        }

        if (files.Count == 0)
            return;

        var added = new List<(string Name, string Size)>();
        foreach (var file in files)
        {
            var sizeText = string.Empty;
            try
            {
                var properties = await file.GetBasicPropertiesAsync();
                if (properties?.Size is ulong bytes)
                    sizeText = FormatSize(bytes);
            }
            catch
            {
                // Size is optional metadata; keep going without it.
            }

            added.Add((file.Name, sizeText));
        }

        vm.AddAttachments(added);
    }

    private static string FormatSize(ulong bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.#} MB";
    }
}
