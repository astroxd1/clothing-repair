using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class ClientsViewModel : ViewModelBase, IPageViewModel
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private Client? _selectedClient;
    private int? _selectedClientId;
    private string _searchText = string.Empty;
    private string _historyFilter = "all";
    private string _fullName = string.Empty;
    private string _phone = string.Empty;
    private string _notes = string.Empty;
    private string _statusMessage = "";
    private bool _isEditorOpen;
    private bool _isDetailsOpen;
    private ClientInfoViewModel? _details;

    public ClientsViewModel(IDbContextFactory<AppDbContext> factory)
    {
        _factory = factory;
        RefreshCommand = new RelayCommand(RefreshDataAsync);
        NewCommand = new RelayCommand(OpenNew);
        EditCommand = new RelayCommand(OpenEdit, () => SelectedClient is not null);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        SaveCommand = new RelayCommand(SaveAsync);
        DeleteCommand = new RelayCommand(DeleteAsync);
        ViewDetailsCommand = new RelayCommand(ViewDetailsAsync, () => SelectedClient is not null);
        CloseDetailsCommand = new RelayCommand(() => IsDetailsOpen = false);
    }

    public string Title => "Клиенты";
    public string Subtitle => "Контактные данные и история обращений клиентов.";
    public ObservableCollection<Client> Clients { get; } = new();
    public RelayCommand RefreshCommand { get; }
    public RelayCommand NewCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand CloseEditorCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand ViewDetailsCommand { get; }
    public RelayCommand CloseDetailsCommand { get; }
    public Client? SelectedClient { get => _selectedClient; set { if (SetProperty(ref _selectedClient, value)) { if (value is not null) LoadSelection(value); EditCommand.RaiseCanExecuteChanged(); ViewDetailsCommand.RaiseCanExecuteChanged(); } } }
    public bool IsDetailsOpen { get => _isDetailsOpen; private set => SetProperty(ref _isDetailsOpen, value); }
    public ClientInfoViewModel? Details { get => _details; private set => SetProperty(ref _details, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ScheduleRefresh(RefreshDataAsync); } }
    public string HistoryFilter { get => _historyFilter; set { if (SetProperty(ref _historyFilter, value)) ScheduleRefresh(RefreshDataAsync, 0); } }
    public string FullName { get => _fullName; set => SetProperty(ref _fullName, value); }
    public string Phone { get => _phone; set => SetProperty(ref _phone, value); }
    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public bool IsEditorOpen { get => _isEditorOpen; private set => SetProperty(ref _isEditorOpen, value); }

    private Task RefreshDataAsync() => RunSerializedRefreshAsync(LoadAsync);

    private async Task ViewDetailsAsync()
    {
        if (SelectedClient is not { } selected) return;
        await using var db = await _factory.CreateDbContextAsync();
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(x => x.Id == selected.Id);
        if (client is null)
        {
            StatusMessage = "Клиент не найден. Обновите список.";
            return;
        }

        var orders = await db.Orders.AsNoTracking().Where(x => x.ClientId == client.Id)
            .OrderByDescending(x => x.AcceptedAt)
            .Select(x => new OrderListItemViewModel
            {
                Id = x.Id, ClientName = x.Client.FullName, AcceptedAt = x.AcceptedAt,
                PlannedReadyAt = x.PlannedReadyAt, Status = x.Status, ItemCount = x.Items.Count
            }).ToListAsync();
        Details = new ClientInfoViewModel
        {
            FullName = client.FullName, Phone = client.Phone, Notes = client.Notes,
            CreatedAt = client.CreatedAt, Orders = orders
        };
        IsDetailsOpen = true;
    }

    private async Task LoadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var term = SearchText.Trim();
        var query = db.Clients.AsNoTracking().AsQueryable();
        if (HistoryFilter == "with-orders") query = query.Where(x => x.Orders.Any());
        else if (HistoryFilter == "without-orders") query = query.Where(x => !x.Orders.Any());
        if (term.Length > 0)
        {
            var pattern = SearchMatching.BuildPattern(term);
            query = query.Where(x => EF.Functions.Glob(x.FullName, pattern) || EF.Functions.Glob(x.Phone, pattern) ||
                (x.Notes != null && EF.Functions.Glob(x.Notes, pattern)));
        }
        var rows = await query.OrderBy(x => x.FullName).ToListAsync();
        Clients.Clear();
        foreach (var row in rows) Clients.Add(row);
        StatusMessage = $"Найдено клиентов: {rows.Count}.";
    }

    private void LoadSelection(Client client)
    {
        _selectedClientId = client.Id;
        FullName = client.FullName;
        Phone = client.Phone;
        Notes = client.Notes ?? string.Empty;
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Phone))
        {
            StatusMessage = "Укажите имя и телефон клиента.";
            return;
        }
        if (FullName.Trim().Length > 120 || Phone.Trim().Length > 32 || Notes.Trim().Length > 600)
        {
            StatusMessage = "Максимальная длина: имя — 120, телефон — 32, примечание — 600 символов.";
            return;
        }

        await using var db = await _factory.CreateDbContextAsync();
        var isNew = _selectedClientId is null;
        var client = isNew ? new Client() : await db.Clients.FindAsync(_selectedClientId!.Value);
        if (client is null) { StatusMessage = "Клиент уже удалён. Обновите список."; return; }
        client.FullName = FullName.Trim();
        client.Phone = Phone.Trim();
        client.Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        if (isNew) db.Clients.Add(client);
        await db.SaveChangesAsync();
        var savedMessage = isNew ? "Клиент добавлен." : "Данные клиента сохранены.";
        ClearForm();
        IsEditorOpen = false;
        await LoadAsync();
        StatusMessage = savedMessage;
    }

    private async Task DeleteAsync(object? parameter)
    {
        var selectedClient = parameter as Client ?? SelectedClient;
        if (selectedClient is null)
        {
            StatusMessage = "Выберите клиента в списке для удаления.";
            return;
        }

        await using var db = await _factory.CreateDbContextAsync();
        var client = await db.Clients.FindAsync(selectedClient.Id);
        if (client is null)
        {
            StatusMessage = "Клиент уже удалён. Обновите список.";
            return;
        }

        if (await db.Orders.AnyAsync(x => x.ClientId == client.Id))
        {
            StatusMessage = "У клиента есть заказы. Удаление невозможно, чтобы сохранить историю заказов.";
            return;
        }

        db.Clients.Remove(client);
        await db.SaveChangesAsync();
        ClearForm();
        IsEditorOpen = false;
        await LoadAsync();
        StatusMessage = "Клиент удалён.";
    }
    private void ClearForm()
    {
        _selectedClientId = null;
        SelectedClient = null;
        FullName = Phone = Notes = string.Empty;
    }

    private void OpenNew()
    {
        ClearForm();
        IsEditorOpen = true;
    }

    private void OpenEdit()
    {
        if (SelectedClient is not null)
        {
            LoadSelection(SelectedClient);
            IsEditorOpen = true;
        }
    }
}
