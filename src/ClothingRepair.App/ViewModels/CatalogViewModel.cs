using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class CatalogViewModel : ViewModelBase, IPageViewModel
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private RepairService? _selectedService;
    private int? _selectedServiceId;
    private string _searchText = string.Empty;
    private string _activityFilter = "all";
    private string _name = string.Empty;
    private string _description = string.Empty;
    private decimal _basePrice;
    private bool _isActive = true;
    private string _statusMessage = "";
    private bool _isEditorOpen;

    public CatalogViewModel(IDbContextFactory<AppDbContext> factory)
    {
        _factory = factory;
        RefreshCommand = new RelayCommand(RefreshDataAsync);
        NewCommand = new RelayCommand(OpenNew);
        EditCommand = new RelayCommand(OpenEdit, () => SelectedService is not null);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        SaveCommand = new RelayCommand(SaveAsync);
        DeleteCommand = new RelayCommand(DeleteAsync);
    }

    public string Title => "Услуги";
    public string Subtitle => "Справочник работ и базовых цен. Цена в уже принятом заказе сохраняется отдельно.";
    public ObservableCollection<RepairService> Services { get; } = new();
    public RelayCommand RefreshCommand { get; }
    public RelayCommand NewCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand CloseEditorCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RepairService? SelectedService { get => _selectedService; set { if (SetProperty(ref _selectedService, value)) { if (value is not null) LoadSelection(value); EditCommand.RaiseCanExecuteChanged(); } } }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ScheduleRefresh(RefreshDataAsync); } }
    public string ActivityFilter { get => _activityFilter; set { if (SetProperty(ref _activityFilter, value)) ScheduleRefresh(RefreshDataAsync, 0); } }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Description { get => _description; set => SetProperty(ref _description, value); }
    public decimal BasePrice { get => _basePrice; set => SetProperty(ref _basePrice, value); }
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public bool IsEditorOpen { get => _isEditorOpen; private set => SetProperty(ref _isEditorOpen, value); }

    private Task RefreshDataAsync() => RunSerializedRefreshAsync(LoadAsync);

    private async Task LoadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var term = SearchText.Trim();
        var query = db.Services.AsNoTracking().AsQueryable();
        if (ActivityFilter == "active") query = query.Where(x => x.IsActive);
        else if (ActivityFilter == "inactive") query = query.Where(x => !x.IsActive);
        if (term.Length > 0)
        {
            var pattern = SearchMatching.BuildPattern(term);
            query = query.Where(x => EF.Functions.Glob(x.Name, pattern) ||
                (x.Description != null && EF.Functions.Glob(x.Description, pattern)));
        }
        var rows = await query.OrderBy(x => x.Name).ToListAsync();
        Services.Clear();
        foreach (var row in rows) Services.Add(row);
        StatusMessage = $"Услуг в списке: {rows.Count}.";
    }

    private void LoadSelection(RepairService service)
    {
        _selectedServiceId = service.Id;
        Name = service.Name;
        Description = service.Description ?? string.Empty;
        BasePrice = service.BasePrice;
        IsActive = service.IsActive;
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Name) || BasePrice < 0)
        {
            StatusMessage = "Укажите название услуги и неотрицательную цену.";
            return;
        }
        if (Name.Trim().Length > 100 || Description.Trim().Length > 500)
        {
            StatusMessage = "Максимальная длина: название услуги — 100, описание — 500 символов.";
            return;
        }

        await using var db = await _factory.CreateDbContextAsync();
        var isNew = _selectedServiceId is null;
        var service = isNew ? new RepairService() : await db.Services.FindAsync(_selectedServiceId!.Value);
        if (service is null) { StatusMessage = "Услуга уже удалена. Обновите список."; return; }
        service.Name = Name.Trim();
        service.Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        service.BasePrice = decimal.Round(BasePrice, 2, MidpointRounding.AwayFromZero);
        service.IsActive = IsActive;
        if (isNew) db.Services.Add(service);
        await db.SaveChangesAsync();
        var savedMessage = isNew ? "Услуга добавлена." : "Услуга сохранена.";
        ClearForm();
        IsEditorOpen = false;
        await LoadAsync();
        StatusMessage = savedMessage;
    }

    public async Task SaveActiveAsync(RepairService changedService)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var service = await db.Services.FindAsync(changedService.Id);
        if (service is null)
        {
            await LoadAsync();
            StatusMessage = "Услуга уже удалена. Список обновлён.";
            return;
        }

        var wasActive = service.IsActive;
        service.IsActive = changedService.IsActive;
        try
        {
            await db.SaveChangesAsync();
        }
        catch
        {
            service.IsActive = wasActive;
            changedService.IsActive = wasActive;
            throw;
        }
        if (_selectedServiceId == service.Id) IsActive = service.IsActive;
        await RefreshDataAsync();
        StatusMessage = service.IsActive ? "Услуга включена для новых заказов." : "Услуга отключена для новых заказов.";
    }

    private async Task DeleteAsync(object? parameter)
    {
        var selectedService = parameter as RepairService ?? SelectedService;
        if (selectedService is null)
        {
            StatusMessage = "Выберите услугу в списке для удаления.";
            return;
        }

        await using var db = await _factory.CreateDbContextAsync();
        var service = await db.Services.FindAsync(selectedService.Id);
        if (service is null)
        {
            StatusMessage = "Услуга уже удалена. Обновите список.";
            return;
        }

        if (await db.OrderServiceLines.AnyAsync(x => x.RepairServiceId == service.Id))
        {
            StatusMessage = "Эта услуга есть в заказах, поэтому удалить её нельзя. Отключите её для новых заказов.";
            return;
        }

        db.Services.Remove(service);
        await db.SaveChangesAsync();
        ClearForm();
        IsEditorOpen = false;
        await LoadAsync();
        StatusMessage = "Услуга удалена.";
    }
    private void ClearForm()
    {
        _selectedServiceId = null;
        SelectedService = null;
        Name = Description = string.Empty;
        BasePrice = 0;
        IsActive = true;
    }

    private void OpenNew()
    {
        ClearForm();
        IsEditorOpen = true;
    }

    private void OpenEdit()
    {
        if (SelectedService is not null)
        {
            LoadSelection(SelectedService);
            IsEditorOpen = true;
        }
    }
}
