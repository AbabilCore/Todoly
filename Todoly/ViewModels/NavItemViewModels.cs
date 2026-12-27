using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using ReactiveUI;
using Todoly.Models;
using Todoly.Services;

namespace Todoly.ViewModels;

public sealed class ListNavItemViewModel : ViewModelBase
{
    private bool _isSelected;

    public ListNavItemViewModel(TodoList list, Action<TodoList> onSelect, Action<TodoList> onEdit, Action<TodoList> onDelete)
    {
        List = list;
        SelectCommand = new RelayCommand(() => onSelect(List));
        EditCommand = new RelayCommand(() => onEdit(List));
        DeleteCommand = new RelayCommand(() => onDelete(List));
    }

    public TodoList List { get; }
    public RelayCommand SelectCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }

    public string Name => List.Name;
    public string ColorKey => List.ColorKey;
    public string ColorHex => ListPalette.Hex(List.ColorKey);
    public IBrush IconBackground => BrushFactory.Solid(ColorHex);
    public Geometry IconGeometry => AppIcons.Get(List.IconKey);

    public bool IsSelected
    {
        get => _isSelected;
        set => this.RaiseAndSetIfChanged(ref _isSelected, value);
    }

    public void Refresh()
    {
        this.RaisePropertyChanged(nameof(Name));
        this.RaisePropertyChanged(nameof(ColorKey));
        this.RaisePropertyChanged(nameof(ColorHex));
        this.RaisePropertyChanged(nameof(IconBackground));
        this.RaisePropertyChanged(nameof(IconGeometry));
    }
}

public sealed class ListIconOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public ListIconOptionViewModel(string key, string label, Action<ListIconOptionViewModel> onSelect)
    {
        Key = key;
        Label = label;
        IconGeometry = AppIcons.Get(key);
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public string Key { get; }
    public string Label { get; }
    public Geometry IconGeometry { get; }
    public RelayCommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => this.RaiseAndSetIfChanged(ref _isSelected, value);
    }
}

public sealed class ColorOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public ColorOptionViewModel(string key, string label, string hex, Action<ColorOptionViewModel> onSelect)
    {
        Key = key;
        Label = label;
        Hex = hex;
        Brush = BrushFactory.Solid(hex);
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public string Key { get; }
    public string Label { get; }
    public string Hex { get; }
    public IBrush Brush { get; }
    public RelayCommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => this.RaiseAndSetIfChanged(ref _isSelected, value);
    }
}

public sealed class ColorSelectionViewModel : ViewModelBase
{
    private string _colorText = string.Empty;
    private string _selectedColorKey = "blue";
    private string _colorErrorText = string.Empty;
    private IBrush _previewColorBrush = BrushFactory.Solid("#2564CF");

    public ColorSelectionViewModel()
    {
        foreach (var color in ListPalette.Colors)
            Colors.Add(new ColorOptionViewModel(color.Key, color.Label, color.Hex, SelectColor));
        SetColor("blue");
    }

    public ObservableCollection<ColorOptionViewModel> Colors { get; } = new();
    public string SelectedColorKey => _selectedColorKey;
    public IBrush PreviewColorBrush => _previewColorBrush;
    public string ColorErrorText => _colorErrorText;
    public bool HasColorError => !string.IsNullOrEmpty(_colorErrorText);

    public string ColorText
    {
        get => _colorText;
        set
        {
            var next = value ?? string.Empty;
            if (_colorText == next)
                return;

            _colorText = next;
            this.RaisePropertyChanged(nameof(ColorText));
            UpdateColorFromText();
        }
    }

    public void SetColor(string value)
    {
        var preset = ListPalette.Colors.FirstOrDefault(color => color.Key.Equals(value, StringComparison.OrdinalIgnoreCase));
        var next = preset?.Hex ?? (ListPalette.TryNormalizeColor(value, out var hex) ? hex : value);
        if (_colorText == next)
        {
            UpdateColorFromText();
            return;
        }
        ColorText = next;
    }

    private void SelectColor(ColorOptionViewModel color) => ColorText = color.Hex;

    private void UpdateColorFromText()
    {
        if (!ListPalette.TryNormalizeColor(_colorText, out var normalized))
        {
            _colorErrorText = "Enter a hex color (#RRGGBB) or RGB values (for example 37, 100, 207).";
            this.RaisePropertyChanged(nameof(ColorErrorText));
            this.RaisePropertyChanged(nameof(HasColorError));
            return;
        }

        var preset = ListPalette.Colors.FirstOrDefault(color =>
            string.Equals(color.Hex, normalized, StringComparison.OrdinalIgnoreCase));
        _selectedColorKey = preset?.Key ?? normalized;
        _previewColorBrush = BrushFactory.Solid(normalized);
        _colorErrorText = string.Empty;

        foreach (var option in Colors)
            option.IsSelected = ReferenceEquals(option, preset);

        this.RaisePropertyChanged(nameof(SelectedColorKey));
        this.RaisePropertyChanged(nameof(PreviewColorBrush));
        this.RaisePropertyChanged(nameof(ColorErrorText));
        this.RaisePropertyChanged(nameof(HasColorError));
    }
}

public sealed class RepeatOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public RepeatOptionViewModel(string key, string label, string description, Action<RepeatOptionViewModel> onSelect)
    {
        Key = key;
        Label = label;
        Description = description;
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public string Key { get; }
    public string Label { get; }
    public string Description { get; }
    public RelayCommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => this.RaiseAndSetIfChanged(ref _isSelected, value);
    }
}
