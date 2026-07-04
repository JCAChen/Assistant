using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using EcomAssistant.Data.Models;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class ProductViewModel : ViewModelBase
{
    private readonly LinkService _linkService;
    private readonly ExportService _exportService;
    private readonly CategoryService _categoryService;

    private ObservableCollection<ProductLink> _links = new();
    private string _importText = string.Empty;
    private string _importResult = string.Empty;
    private string _statusFilter = "全部";
    private string _dateFrom = string.Empty;
    private string _dateTo = string.Empty;
    private int _currentPage = 1;
    private int _pageSize = 50;
    private int _totalCount;
    private List<ProductLink> _selectedLinks = new();
    private bool _isAllSelected;
    private ObservableCollection<Category> _importCategories = new();
    private Category? _selectedImportCategory;

    public int StoreId { get; set; }

    public ObservableCollection<ProductLink> Links { get => _links; set => SetProperty(ref _links, value); }
    public string ImportText { get => _importText; set => SetProperty(ref _importText, value); }
    public string ImportResult { get => _importResult; set => SetProperty(ref _importResult, value); }
    public string StatusFilter { get => _statusFilter; set { SetProperty(ref _statusFilter, value); LoadLinks(); } }
    public string DateFrom { get => _dateFrom; set => SetProperty(ref _dateFrom, value); }
    public string DateTo { get => _dateTo; set => SetProperty(ref _dateTo, value); }

    public int TotalCount { get => _totalCount; set => SetProperty(ref _totalCount, value); }
    public int CurrentPage { get => _currentPage; set => SetProperty(ref _currentPage, value); }

    public int PageSize
    {
        get => _pageSize;
        set
        {
            if (SetProperty(ref _pageSize, value))
            {
                _currentPage = 1;
                OnPropertyChanged(nameof(CurrentPage));
                LoadLinks();
                OnPropertyChanged(nameof(PageInfo));
            }
        }
    }

    public List<int> PageSizeOptions { get; } = new() { 20, 50, 100, 200, 500 };

    public string PageInfo => $"第 {CurrentPage} 页 / 共 {Math.Ceiling((double)TotalCount / PageSize)} 页 · 共 {TotalCount} 条";
    public List<ProductLink> SelectedLinks { get => _selectedLinks; set => SetProperty(ref _selectedLinks, value); }

    public bool IsAllSelected
    {
        get => _isAllSelected;
        set
        {
            if (SetProperty(ref _isAllSelected, value))
            {
                foreach (var link in _links)
                    link.IsSelected = value;
                Links = new ObservableCollection<ProductLink>(_links);
                RefreshSelectedLinks();
            }
        }
    }

    public ObservableCollection<Category> ImportCategories { get => _importCategories; set => SetProperty(ref _importCategories, value); }
    public Category? SelectedImportCategory { get => _selectedImportCategory; set => SetProperty(ref _selectedImportCategory, value); }

    public List<string> StatusOptions { get; } = new() { "全部", "待上架", "已上架", "已下架", "废弃" };

    public ICommand ImportCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand PrevPageCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand BatchListCommand { get; }
    public ICommand BatchDelistCommand { get; }
    public ICommand BatchDiscardCommand { get; }
    public ICommand BatchResetCommand { get; }
    public ICommand BatchDeleteCommand { get; }
    public ICommand RefreshCommand { get; }

    public ProductViewModel(LinkService linkService, ExportService exportService, CategoryService categoryService)
    {
        _linkService = linkService;
        _exportService = exportService;
        _categoryService = categoryService;

        ImportCommand = new RelayCommand(ExecuteImport);
        SearchCommand = new RelayCommand(_ => LoadLinks());
        PrevPageCommand = new RelayCommand(_ => { if (_currentPage > 1) { _currentPage--; LoadLinks(); } });
        NextPageCommand = new RelayCommand(_ => { if (_currentPage * PageSize < _totalCount) { _currentPage++; LoadLinks(); } });
        ExportCommand = new RelayCommand(ExecuteExport);
        BatchListCommand = new RelayCommand(ExecuteBatchList);
        BatchDelistCommand = new RelayCommand(ExecuteBatchDelist);
        BatchDiscardCommand = new RelayCommand(ExecuteBatchDiscard);
        BatchResetCommand = new RelayCommand(ExecuteBatchReset);
        BatchDeleteCommand = new RelayCommand(ExecuteBatchDelete);
        RefreshCommand = new RelayCommand(_ => LoadLinks());
    }

    public void LoadImportCategories()
    {
        if (StoreId == 0) return;
        var cats = _categoryService.GetCategories(StoreId);
        ImportCategories = new ObservableCollection<Category>(cats);
    }

    public void LoadLinks()
    {
        if (StoreId == 0) return;

        int? statusFilter = null;
        if (_statusFilter != "全部")
        {
            statusFilter = _statusFilter switch
            {
                "待上架" => 0, "已上架" => 1, "已下架" => 2, "废弃" => 3, _ => null
            };
        }

        _totalCount = _linkService.GetLinkCount(StoreId, statusFilter, null, _dateFrom, _dateTo);
        var links = _linkService.GetLinks(StoreId, statusFilter, null, _dateFrom, _dateTo, _currentPage, PageSize);
        Links = new ObservableCollection<ProductLink>(links);
        _isAllSelected = false;
        _selectedLinks = new();
        OnPropertyChanged(nameof(PageInfo));
        OnPropertyChanged(nameof(IsAllSelected));
        OnPropertyChanged(nameof(SelectedLinks));
    }

    public void RefreshSelectedLinks()
    {
        _selectedLinks = _links.Where(l => l.IsSelected).ToList();
        OnPropertyChanged(nameof(SelectedLinks));
    }

    private void ExecuteImport(object? _)
    {
        if (StoreId == 0)
        {
            ImportResult = "请先选择店铺";
            return;
        }

        if (string.IsNullOrWhiteSpace(_importText))
        {
            ImportResult = "请粘贴商品链接";
            return;
        }

        try
        {
            int? catId = _selectedImportCategory?.Id;
            var result = _linkService.ImportLinks(_importText, StoreId, "手动导入", "admin", catId);
            ImportResult = $"导入完成: 新增 {result.New} 条, 重复 {result.Duplicate} 条, 无效 {result.Invalid} 条";
            ImportText = string.Empty;
            OnPropertyChanged(nameof(ImportText));
            LoadLinks();
        }
        catch (Exception ex)
        {
            ImportResult = $"导入失败: {ex.Message}";
        }
    }

    private void ExecuteExport(object? _)
    {
        if (StoreId == 0) return;

        try
        {
            var exportDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "电商助手导出");
            Directory.CreateDirectory(exportDir);

            int? statusFilter = null;
            if (_statusFilter != "全部")
                statusFilter = _statusFilter switch { "待上架" => 0, "已上架" => 1, "已下架" => 2, "废弃" => 3, _ => null };

            var allLinks = _linkService.GetLinks(StoreId, statusFilter, null, _dateFrom, _dateTo, 1, 100000);
            var path = _exportService.ExportLinks(allLinks, exportDir);

            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            ImportResult = $"导出成功: 已在资源管理器中打开文件";
        }
        catch (Exception ex)
        {
            ImportResult = $"导出失败: {ex.Message}";
        }
    }

    private void ExecuteBatchList(object? _) => ExecuteBatchStatus("list", 1, "已上架");
    private void ExecuteBatchDelist(object? _) => ExecuteBatchStatus("delist", 2, "已下架");
    private void ExecuteBatchDiscard(object? _) => ExecuteBatchStatus("discard", 3, "废弃");
    private void ExecuteBatchReset(object? _) => ExecuteBatchStatus("reset", 0, "待上架");

    private void ExecuteBatchDelete(object? _)
    {
        RefreshSelectedLinks();
        if (_selectedLinks.Count == 0)
        {
            ImportResult = "请先勾选要删除的链接";
            return;
        }

        var result = MessageBox.Show(
            $"⚠️ 确定要删除选中的 {_selectedLinks.Count} 条链接吗？\n\n此操作不可撤销！",
            "删除确认", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        var ids = _selectedLinks.Select(l => l.Id).ToList();
        var deleted = _linkService.BatchDelete(ids);
        ImportResult = $"已删除 {deleted} 条链接";
        LoadLinks();
    }

    private void ExecuteBatchStatus(string target, int newStatus, string label)
    {
        RefreshSelectedLinks();
        if (_selectedLinks.Count == 0)
        {
            ImportResult = "请先勾选要操作的链接";
            return;
        }

        var result = MessageBox.Show($"确认将 {_selectedLinks.Count} 条链接改为「{label}」?",
            "批量操作确认", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        var ids = _selectedLinks.Select(l => l.Id).ToList();
        _linkService.BatchUpdateStatus(ids, newStatus);
        LoadLinks();
    }
}
