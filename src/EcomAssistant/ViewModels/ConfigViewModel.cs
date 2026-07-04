using System.Collections.ObjectModel;
using System.Windows.Input;
using EcomAssistant.Data.Models;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class ConfigViewModel : ViewModelBase
{
    private readonly ConfigService _service;
    private ObservableCollection<SystemConfig> _configs = new();
    private ObservableCollection<LogisticsKeyword> _keywords = new();
    private string _selectedCategory = "url";
    private string _newKeyword = string.Empty;
    private string _newKeywordMeaning = string.Empty;

    public string SelectedCategory { get => _selectedCategory; set { SetProperty(ref _selectedCategory, value); LoadConfigs(); } }
    public ObservableCollection<SystemConfig> Configs { get => _configs; set => SetProperty(ref _configs, value); }
    public ObservableCollection<LogisticsKeyword> Keywords { get => _keywords; set => SetProperty(ref _keywords, value); }

    public string NewKeyword { get => _newKeyword; set => SetProperty(ref _newKeyword, value); }
    public string NewKeywordMeaning { get => _newKeywordMeaning; set => SetProperty(ref _newKeywordMeaning, value); }
    public int StoreId { get; set; }

    public List<string> ConfigCategories { get; } = new() { "url", "rpa", "threshold" };

    public ICommand SaveCommand { get; }
    public ICommand AddKeywordCommand { get; }
    public ICommand ToggleKeywordCommand { get; }
    public ICommand DeleteKeywordCommand { get; }
    public ICommand SelectCategoryCommand { get; }

    public ConfigViewModel(ConfigService service)
    {
        _service = service;

        SaveCommand = new RelayCommand(ExecuteSave);
        AddKeywordCommand = new RelayCommand(ExecuteAddKeyword);
        ToggleKeywordCommand = new RelayCommand(ExecuteToggleKeyword);
        DeleteKeywordCommand = new RelayCommand(ExecuteDeleteKeyword);
        SelectCategoryCommand = new RelayCommand(param =>
        {
            if (param is string cat)
                SelectedCategory = cat;
        });

        LoadConfigs();
        LoadKeywords();
    }

    public void LoadConfigs()
    {
        var configs = _service.GetByCategory(_selectedCategory);
        Configs = new ObservableCollection<SystemConfig>(configs);
    }

    private void ExecuteSave(object? _)
    {
        foreach (var c in _configs)
        {
            _service.Set(c.Category, c.ConfigKey, c.ConfigValue);
        }
        _service.Reload();
        LoadConfigs();
    }

    public void LoadKeywords()
    {
        Keywords = new ObservableCollection<LogisticsKeyword>(_service.GetKeywords());
    }

    private void ExecuteAddKeyword(object? _)
    {
        if (string.IsNullOrWhiteSpace(_newKeyword)) return;
        _service.AddKeyword(_newKeyword.Trim(), _newKeywordMeaning.Trim());
        NewKeyword = string.Empty;
        NewKeywordMeaning = string.Empty;
        LoadKeywords();
    }

    private void ExecuteToggleKeyword(object? parameter)
    {
        if (parameter is not LogisticsKeyword kw) return;
        _service.ToggleKeyword(kw.Id, kw.IsActive == 0);
        LoadKeywords();
    }

    private void ExecuteDeleteKeyword(object? parameter)
    {
        if (parameter is not LogisticsKeyword kw) return;
        _service.DeleteKeyword(kw.Id);
        LoadKeywords();
    }
}
