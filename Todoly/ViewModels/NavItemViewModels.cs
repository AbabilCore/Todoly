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

public sealed class ListGroupViewModel : ViewModelBase
{
    private bool _isEditingName;
    private string _nameDraft;
    private readonly Action<ListGroupViewModel> _onToggle;
    private readonly Action<ListGroupViewModel> _onRename;
    private readonly Action<ListGroupViewModel> _onDelete;
    private readonly Action<ListGroupViewModel> _onNewList;

    public ListGroupViewModel(
        TodoListGroup group,
        bool beginEditing,
        Action<ListGroupViewModel> onToggle,
        Action<ListGroupViewModel> onRename,
        Action<ListGroupViewModel> onDelete,
        Action<ListGroupViewModel> onNewList)
    {
        Group = group;
        _nameDraft = group.Name;
        _onToggle = onToggle;
        _onRename = onRename;
        _onDelete = onDelete;
        _onNewList = onNewList;
        IsEditingName = beginEditing;
        ToggleExpandedCommand = new RelayCommand(() => _onToggle(this));
        RenameCommand = new RelayCommand(() => _onRename(this));
        DeleteCommand = new RelayCommand(() => _onDelete(this));
        NewListCommand = new RelayCommand(() => _onNewList(this));
        SaveNameCommand = new RelayCommand(() => _onRename(this));
    }

    public TodoListGroup Group { get; }
    public ObservableCollection<ListNavItemViewModel> Lists { get; } = new();
    public RelayCommand ToggleExpandedCommand { get; }
    public RelayCommand RenameCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand NewListCommand { get; }
    public RelayCommand SaveNameCommand { get; }
    public event EventHandler? RenameRequested;

    public string Name => Group.Name;
    public string ListCountText => Lists.Count.ToString();
    public bool IsExpanded => !Group.IsCollapsed;
    public Geometry ChevronGeometry => AppIcons.Get(IsExpanded ? "chevron-down" : "chevron-right");

    public bool IsEditingName
    {
        get => _isEditingName;
        private set => this.RaiseAndSetIfChanged(ref _isEditingName, value);
    }

    public string NameDraft
    {
        get => _nameDraft;
        set => this.RaiseAndSetIfChanged(ref _nameDraft, value);
    }

    public void BeginRename()
    {
        NameDraft = Group.Name;
        IsEditingName = true;
        RenameRequested?.Invoke(this, EventArgs.Empty);
    }

    public void FinishRename(string name)
    {
        Group.Name = name;
        NameDraft = name;
        IsEditingName = false;
        this.RaisePropertyChanged(nameof(Name));
    }

    public void CancelRename()
    {
        NameDraft = Group.Name;
        IsEditingName = false;
    }

    public void RefreshExpanded()
    {
        this.RaisePropertyChanged(nameof(IsExpanded));
        this.RaisePropertyChanged(nameof(ChevronGeometry));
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
