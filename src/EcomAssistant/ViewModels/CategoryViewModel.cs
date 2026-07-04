using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using EcomAssistant.Data.Models;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class CategoryViewModel : ViewModelBase
{
    private readonly CategoryService _service;
    private readonly AuthService _auth;

    private ObservableCollection<Category> _categories = new();
    private ObservableCollection<Category> _rootCategories = new();
    private Category? _selectedCategory;
    private Category? _selectedParent;
    private string _newName = string.Empty;
    private string _newPrice = string.Empty;
    private string _editName = string.Empty;
    private string _editPrice = string.Empty;
    private string _editParentName = string.Empty;

    /// <summary>所有类目（用于DataGrid展示）</summary>
    public ObservableCollection<Category> Categories { get => _categories; set => SetProperty(ref _categories, value); }

    /// <summary>顶级类目（用于新增时选择父类目）</summary>
    public ObservableCollection<Category> RootCategories { get => _rootCategories; set => SetProperty(ref _rootCategories, value); }

    public Category? SelectedCategory { get => _selectedCategory; set { SetProperty(ref _selectedCategory, value); LoadEditForm(); } }

    /// <summary>新增时选择的父类目</summary>
    public Category? SelectedParent { get => _selectedParent; set => SetProperty(ref _selectedParent, value); }

    public string NewName { get => _newName; set => SetProperty(ref _newName, value); }
    public string NewPrice { get => _newPrice; set => SetProperty(ref _newPrice, value); }
    public string EditName { get => _editName; set => SetProperty(ref _editName, value); }
    public string EditPrice { get => _editPrice; set => SetProperty(ref _editPrice, value); }
    public string EditParentName { get => _editParentName; set => SetProperty(ref _editParentName, value); }
    public int StoreId { get; set; }

    public ICommand AddCategoryCommand { get; }
    public ICommand UpdateCategoryCommand { get; }
    public ICommand DeleteCategoryCommand { get; }

    public CategoryViewModel(CategoryService service, AuthService auth)
    {
        _service = service;
        _auth = auth;
        AddCategoryCommand = new RelayCommand(ExecuteAdd);
        UpdateCategoryCommand = new RelayCommand(ExecuteUpdate);
        DeleteCategoryCommand = new RelayCommand(ExecuteDelete);
    }

    public void LoadCategories()
    {
        if (StoreId == 0) return;
        var cats = _service.GetCategories(StoreId);
        Categories = new ObservableCollection<Category>(cats);
        RootCategories = new ObservableCollection<Category>(
            cats.Where(c => c.ParentId == 0).ToList());
    }

    private void ExecuteAdd(object? _)
    {
        if (StoreId == 0 || string.IsNullOrWhiteSpace(_newName)) return;

        double? price = double.TryParse(_newPrice, out var p) ? p : null;

        var cat = new Category
        {
            StoreId = StoreId,
            ParentId = _selectedParent?.Id ?? 0,
            Name = _newName.Trim(),
            Price = price,
            SortOrder = _categories.Count
        };
        _service.AddCategory(cat);

        NewName = string.Empty;
        NewPrice = string.Empty;
        SelectedParent = null;
        LoadCategories();
    }

    private void ExecuteUpdate(object? _)
    {
        if (_selectedCategory == null) return;

        double? price = double.TryParse(_editPrice, out var p) ? p : null;

        _selectedCategory.Name = _editName.Trim();
        _selectedCategory.Price = price;
        _service.UpdateCategory(_selectedCategory);
        LoadCategories();
    }

    private void ExecuteDelete(object? _)
    {
        if (_selectedCategory == null) return;
        var childCount = _categories.Count(c => c.ParentId == _selectedCategory.Id);
        var msg = childCount > 0
            ? $"确认删除类目「{_selectedCategory.Name}」及其 {childCount} 个子类目?\n相关链接的类目标记将被清除。"
            : $"确认删除类目「{_selectedCategory.Name}」?\n相关链接的类目标记将被清除。";

        var result = MessageBox.Show(msg, "删除确认", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        _service.DeleteCategory(_selectedCategory.Id);
        LoadCategories();
    }

    private void LoadEditForm()
    {
        if (_selectedCategory == null) return;
        EditName = _selectedCategory.Name;
        EditPrice = _selectedCategory.Price?.ToString("F0") ?? "";

        var parent = _categories.FirstOrDefault(c => c.Id == _selectedCategory.ParentId);
        EditParentName = parent?.Name ?? "顶级类目";
    }
}
