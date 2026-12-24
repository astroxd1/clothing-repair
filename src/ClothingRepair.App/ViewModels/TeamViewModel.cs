using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class TeamViewModel : ViewModelBase, IPageViewModel
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private Master? _selectedMaster;
    private int? _selectedMasterId;
    private string _fullName = string.Empty;
    private string _phone = string.Empty;
    private string _login = string.Empty;
    private string _temporaryPassword = string.Empty;
    private bool _isActive = true;
    private string _statusMessage = "";
    private string _searchText = string.Empty;
    private string _activityFilter = "all";
    private bool _isEditorOpen;
    private bool _isDetailsOpen;
    private MasterInfoViewModel? _details;

    public TeamViewModel(IDbContextFactory<AppDbContext> factory)
    {
        _factory = factory;
        RefreshCommand = new RelayCommand(RefreshDataAsync);
        NewCommand = new RelayCommand(OpenNew);
        EditCommand = new RelayCommand(OpenEdit, () => SelectedMaster is not null);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        DeleteCommand = new RelayCommand(DeleteAsync);
        ViewDetailsCommand = new RelayCommand(ViewDetailsAsync, () => SelectedMaster is not null);
        CloseDetailsCommand = new RelayCommand(() => IsDetailsOpen = false);
    }

    public string Title => "Мастера и доступ";
    public string Subtitle => "Создайте мастера и его учётную запись. Временный пароль меняется при первом входе.";
    public ObservableCollection<Master> Masters { get; } = new();
    public RelayCommand RefreshCommand { get; }
    public RelayCommand NewCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand CloseEditorCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand ViewDetailsCommand { get; }
    public RelayCommand CloseDetailsCommand { get; }
    public Master? SelectedMaster { get => _selectedMaster; set { if (SetProperty(ref _selectedMaster, value)) { if (value is not null) LoadSelection(value); EditCommand.RaiseCanExecuteChanged(); ViewDetailsCommand.RaiseCanExecuteChanged(); } } }
    public bool IsDetailsOpen { get => _isDetailsOpen; private set => SetProperty(ref _isDetailsOpen, value); }
    public MasterInfoViewModel? Details { get => _details; private set => SetProperty(ref _details, value); }
    public string FullName { get => _fullName; set => SetProperty(ref _fullName, value); }
    public string Phone { get => _phone; set => SetProperty(ref _phone, value); }
    public string Login { get => _login; set => SetProperty(ref _login, value); }
    public string TemporaryPassword { get => _temporaryPassword; set => SetProperty(ref _temporaryPassword, value); }
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ScheduleRefresh(RefreshDataAsync); } }
    public string ActivityFilter { get => _activityFilter; set { if (SetProperty(ref _activityFilter, value)) ScheduleRefresh(RefreshDataAsync, 0); } }
    public bool IsEditorOpen { get => _isEditorOpen; private set => SetProperty(ref _isEditorOpen, value); }

    private Task RefreshDataAsync() => RunSerializedRefreshAsync(LoadAsync);

    private async Task ViewDetailsAsync()
    {
        if (SelectedMaster is not { } selected) return;
        await using var db = await _factory.CreateDbContextAsync();
        var master = await db.Masters.AsNoTracking().Include(x => x.Account)
            .FirstOrDefaultAsync(x => x.Id == selected.Id);
        if (master is null)
        {
            StatusMessage = "Мастер не найден. Обновите список.";
            return;
        }

        var works = await db.OrderServiceLines.AsNoTracking().Where(x => x.MasterId == master.Id)
            .OrderByDescending(x => x.GarmentItem.RepairOrder.AcceptedAt)
            .Select(x => new MasterWorkItemViewModel
            {
                LineId = x.Id, OrderId = x.GarmentItem.RepairOrderId,
                ClientName = x.GarmentItem.RepairOrder.Client.FullName,
                GarmentDescription = x.GarmentItem.Description, ServiceName = x.RepairService.Name,
                Quantity = x.Quantity, UnitPrice = x.UnitPrice,
                PlannedReadyAt = x.GarmentItem.RepairOrder.PlannedReadyAt,
                OrderStatus = x.GarmentItem.RepairOrder.Status,
                IsStarted = x.IsStarted, IsCompleted = x.IsCompleted
            }).ToListAsync();
        Details = new MasterInfoViewModel
        {
            FullName = master.FullName, Phone = master.Phone, Login = master.Account?.UserName,
            IsActive = master.IsActive, Works = works
        };
        IsDetailsOpen = true;
    }

    private async Task LoadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var query = db.Masters.AsNoTracking().Include(x => x.Account).AsQueryable();
        var term = SearchText.Trim();
        if (ActivityFilter == "active") query = query.Where(x => x.IsActive);
        else if (ActivityFilter == "inactive") query = query.Where(x => !x.IsActive);
        if (term.Length > 0)
        {
            var pattern = SearchMatching.BuildPattern(term);
            query = query.Where(x => EF.Functions.Glob(x.FullName, pattern) ||
                (x.Phone != null && EF.Functions.Glob(x.Phone, pattern)) ||
                (x.Account != null && EF.Functions.Glob(x.Account.UserName, pattern)));
        }
        var rows = await query.OrderBy(x => x.FullName).ToListAsync();
        Masters.Clear();
        foreach (var row in rows) Masters.Add(row);
        StatusMessage = $"Мастеров в системе: {rows.Count}.";
    }

    private void LoadSelection(Master master)
    {
        _selectedMasterId = master.Id;
        FullName = master.FullName;
        Phone = master.Phone ?? string.Empty;
        Login = master.Account?.UserName ?? string.Empty;
        TemporaryPassword = string.Empty;
        IsActive = master.IsActive;
    }

    public async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Login))
        {
            StatusMessage = "Укажите имя мастера и логин.";
            return;
        }
        if (FullName.Trim().Length > 120 || Phone.Trim().Length > 32 || Login.Trim().Length > 64)
        {
            StatusMessage = "Максимальная длина: имя — 120, телефон — 32, логин — 64 символа.";
            return;
        }
        if (TemporaryPassword.Length > 128)
        {
            StatusMessage = "Временный пароль не должен быть длиннее 128 символов.";
            return;
        }
        if (_selectedMasterId is null && TemporaryPassword.Length < 8)
        {
            StatusMessage = "Для новой учётной записи задайте временный пароль не короче 8 символов.";
            return;
        }
        if (TemporaryPassword.Length > 0 && TemporaryPassword.Length < 8)
        {
            StatusMessage = "Новый временный пароль должен содержать не менее 8 символов.";
            return;
        }

        var normalizedLogin = Login.Trim().ToLowerInvariant();
        await using var db = await _factory.CreateDbContextAsync();
        var master = _selectedMasterId is null ? new Master() : await db.Masters.FindAsync(_selectedMasterId.Value);
        if (master is null) { StatusMessage = "Мастер не найден. Обновите список."; return; }
        var existingAccount = _selectedMasterId is null
            ? null
            : await db.UserAccounts.FirstOrDefaultAsync(x => x.MasterId == master.Id);
        if (existingAccount is null && TemporaryPassword.Length < 8)
        {
            StatusMessage = "Для новой учётной записи задайте временный пароль не короче 8 символов.";
            return;
        }

        var duplicate = await db.UserAccounts.AnyAsync(x => x.UserName.ToLower() == normalizedLogin && x.MasterId != master.Id);
        if (duplicate) { StatusMessage = "Такой логин уже используется."; return; }
        if (!IsActive && await db.OrderServiceLines.AnyAsync(x => x.MasterId == master.Id && !x.IsCompleted &&
            x.GarmentItem.RepairOrder.Status != OrderStatus.Issued && x.GarmentItem.RepairOrder.Status != OrderStatus.Cancelled))
        {
            StatusMessage = "Нельзя отключить мастера, пока за ним числятся незавершённые работы.";
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        master.FullName = FullName.Trim();
        master.Phone = string.IsNullOrWhiteSpace(Phone) ? null : Phone.Trim();
        master.IsActive = IsActive;
        if (_selectedMasterId is null) db.Masters.Add(master);
        await db.SaveChangesAsync();

        var account = existingAccount ?? await db.UserAccounts.FirstOrDefaultAsync(x => x.MasterId == master.Id);
        if (account is null)
        {
            account = new UserAccount
            {
                UserName = normalizedLogin,
                Password = TemporaryPassword,
                Role = UserRole.Master,
                MasterId = master.Id,
                IsActive = IsActive,
                MustChangePassword = true
            };
            db.UserAccounts.Add(account);
        }
        else
        {
            account.UserName = normalizedLogin;
            account.IsActive = IsActive;
            if (TemporaryPassword.Length > 0)
            {
                account.Password = TemporaryPassword;
                account.MustChangePassword = true;
            }
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        var savedMessage = TemporaryPassword.Length > 0
            ? "Данные сохранены. Мастер сменит временный пароль при входе."
            : "Данные мастера сохранены.";
        ClearForm();
        IsEditorOpen = false;
        await LoadAsync();
        StatusMessage = savedMessage;
    }

    public async Task SaveActiveAsync(Master changedMaster)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var master = await db.Masters.FindAsync(changedMaster.Id);
        if (master is null)
        {
            await LoadAsync();
            StatusMessage = "Мастер уже удалён. Список обновлён.";
            return;
        }

        var wasActive = master.IsActive;
        if (!changedMaster.IsActive && await db.OrderServiceLines.AnyAsync(x => x.MasterId == master.Id && !x.IsCompleted &&
            x.GarmentItem.RepairOrder.Status != OrderStatus.Issued && x.GarmentItem.RepairOrder.Status != OrderStatus.Cancelled))
        {
            changedMaster.IsActive = wasActive;
            if (_selectedMasterId == master.Id) IsActive = wasActive;
            StatusMessage = "Нельзя отключить мастера, пока за ним числятся незавершённые работы.";
            return;
        }

        master.IsActive = changedMaster.IsActive;
        var account = await db.UserAccounts.FirstOrDefaultAsync(x => x.MasterId == master.Id);
        if (account is not null) account.IsActive = master.IsActive;
        try
        {
            await db.SaveChangesAsync();
        }
        catch
        {
            master.IsActive = wasActive;
            if (account is not null) account.IsActive = wasActive;
            changedMaster.IsActive = wasActive;
            throw;
        }

        if (_selectedMasterId == master.Id) IsActive = master.IsActive;
        await RefreshDataAsync();
        StatusMessage = master.IsActive ? "Мастер активен и может получать назначения." : "Мастер отключён.";
    }
    private async Task DeleteAsync(object? parameter)
    {
        var selectedMaster = parameter as Master ?? SelectedMaster;
        if (selectedMaster is null)
        {
            StatusMessage = "Выберите мастера в списке для удаления.";
            return;
        }

        await using var db = await _factory.CreateDbContextAsync();
        var master = await db.Masters.FindAsync(selectedMaster.Id);
        if (master is null)
        {
            StatusMessage = "Мастер уже удалён. Обновите список.";
            return;
        }

        var account = await db.UserAccounts.FirstOrDefaultAsync(x => x.MasterId == master.Id);
        if (await db.OrderServiceLines.AnyAsync(x => x.MasterId == master.Id) ||
            (account is not null && await db.Orders.AnyAsync(x => x.CreatedByUserId == account.Id)))
        {
            StatusMessage = "У мастера есть связанные работы или заказы. Деактивируйте его, чтобы сохранить историю.";
            return;
        }

        if (account is not null) db.UserAccounts.Remove(account);
        db.Masters.Remove(master);
        await db.SaveChangesAsync();
        ClearForm();
        IsEditorOpen = false;
        await LoadAsync();
        StatusMessage = "Мастер удалён.";
    }
    private void ClearForm()
    {
        _selectedMasterId = null;
        SelectedMaster = null;
        FullName = Phone = Login = TemporaryPassword = string.Empty;
        IsActive = true;
    }

    private void OpenNew()
    {
        ClearForm();
        IsEditorOpen = true;
    }

    private void OpenEdit()
    {
        if (SelectedMaster is not null)
        {
            LoadSelection(SelectedMaster);
            IsEditorOpen = true;
        }
    }
}
