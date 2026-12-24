using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class MasterWorkViewModel : ViewModelBase, IPageViewModel
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly AuthenticatedUser _user;
    private MasterWorkItemViewModel? _selectedWork;
    private string _statusMessage = "";
    private string _searchText = string.Empty;
    private string _workFilter = "all";
    private bool _isOrderDetailsOpen;
    private OrderDetailsViewModel? _orderDetails;

    public MasterWorkViewModel(IDbContextFactory<AppDbContext> factory, AuthenticatedUser user)
    {
        _factory = factory;
        _user = user;
        RefreshCommand = new RelayCommand(RefreshDataAsync);
        ViewOrderDetailsCommand = new RelayCommand(ViewOrderDetailsAsync, () => SelectedWork is not null);
        CloseOrderDetailsCommand = new RelayCommand(() => IsOrderDetailsOpen = false);
        StartWorkCommand = new RelayCommand(StartWorkAsync, parameter => parameter is MasterWorkItemViewModel row && row.CanStartWork);
        CompleteWorkCommand = new RelayCommand(CompleteWorkAsync, parameter => parameter is MasterWorkItemViewModel row && row.CanCompleteWork);
    }

    public string Title => "Мои заказы";
    public string Subtitle => "Работы, назначенные вам. Начните выполнение и отметьте результат.";
    public ObservableCollection<MasterWorkItemViewModel> WorkItems { get; } = new();
    public RelayCommand RefreshCommand { get; }
    public RelayCommand ViewOrderDetailsCommand { get; }
    public RelayCommand CloseOrderDetailsCommand { get; }
    public RelayCommand StartWorkCommand { get; }
    public RelayCommand CompleteWorkCommand { get; }
    public MasterWorkItemViewModel? SelectedWork
    {
        get => _selectedWork;
        set { if (SetProperty(ref _selectedWork, value)) ViewOrderDetailsCommand.RaiseCanExecuteChanged(); }
    }
    public bool IsOrderDetailsOpen { get => _isOrderDetailsOpen; private set => SetProperty(ref _isOrderDetailsOpen, value); }
    public OrderDetailsViewModel? OrderDetails { get => _orderDetails; private set => SetProperty(ref _orderDetails, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ScheduleRefresh(RefreshDataAsync); } }
    public string WorkFilter { get => _workFilter; set { if (SetProperty(ref _workFilter, value)) ScheduleRefresh(RefreshDataAsync, 0); } }

    private Task RefreshDataAsync() => RunSerializedRefreshAsync(LoadAsync);

    private async Task ViewOrderDetailsAsync()
    {
        if (SelectedWork is not { } selected || _user.MasterId is not int masterId) return;

        await using var db = await _factory.CreateDbContextAsync();
        var order = await db.Orders.AsNoTracking().AsSplitQuery()
            .Include(x => x.Client)
            .Include(x => x.Items).ThenInclude(x => x.Services).ThenInclude(x => x.RepairService)
            .Include(x => x.Items).ThenInclude(x => x.Services).ThenInclude(x => x.Master)
            .FirstOrDefaultAsync(x => x.Id == selected.OrderId &&
                x.Items.Any(item => item.Services.Any(line => line.MasterId == masterId)));
        if (order is null)
        {
            StatusMessage = "Заказ не найден или больше не назначен вам. Обновите список.";
            return;
        }

        OrderDetails = new OrderDetailsViewModel
        {
            Number = $"Заказ №{order.Id:D5}",
            ClientName = order.Client.FullName,
            ClientPhone = order.Client.Phone,
            AcceptedAt = order.AcceptedAt,
            PlannedReadyAt = order.PlannedReadyAt,
            StatusLabel = order.Status switch
            {
                OrderStatus.Accepted => "Принят",
                OrderStatus.InProgress => "В работе",
                OrderStatus.ReadyForPickup => "Готов к выдаче",
                OrderStatus.Issued => "Выдан",
                OrderStatus.Cancelled => "Отменён",
                _ => "Неизвестно"
            },
            Comment = order.Comment,
            Items = order.Items.OrderBy(item => item.Id).Select(item => new OrderDetailsItemViewModel
            {
                Description = item.Description,
                DefectDescription = item.DefectDescription,
                Services = item.Services.OrderBy(line => line.Id).Select(line => new OrderDetailsServiceViewModel
                {
                    ServiceName = line.RepairService.Name,
                    MasterName = line.Master.FullName,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice,
                    WorkStatusLabel = line.IsCompleted ? "Готово" :
                        order.Status is not (OrderStatus.Accepted or OrderStatus.InProgress) ? "Не завершена" :
                        line.IsStarted ? "В работе" : "Ожидает"
                }).ToList()
            }).ToList()
        };
        IsOrderDetailsOpen = true;
    }

    private async Task LoadAsync()
    {
        if (_user.MasterId is null) { StatusMessage = "Учётная запись не связана с карточкой мастера."; return; }
        await using var db = await _factory.CreateDbContextAsync();
        var query = db.OrderServiceLines.AsNoTracking()
            .Where(line => line.MasterId == _user.MasterId.Value &&
                line.GarmentItem.RepairOrder.Status != OrderStatus.Issued &&
                line.GarmentItem.RepairOrder.Status != OrderStatus.Cancelled);
        var term = SearchText.Trim();
        if (WorkFilter == "unfinished") query = query.Where(line => !line.IsCompleted);
        else if (WorkFilter == "completed") query = query.Where(line => line.IsCompleted);
        if (term.Length > 0)
        {
            var pattern = SearchMatching.BuildPattern(term);
            var hasNumber = OrderNumberSearch.TryParse(term, out var orderNumber);
            query = query.Where(line => (hasNumber && line.GarmentItem.RepairOrderId == orderNumber) ||
                EF.Functions.Glob(line.GarmentItem.RepairOrder.Client.FullName, pattern) ||
                EF.Functions.Glob(line.GarmentItem.Description, pattern) ||
                (line.GarmentItem.DefectDescription != null && EF.Functions.Glob(line.GarmentItem.DefectDescription, pattern)) ||
                EF.Functions.Glob(line.RepairService.Name, pattern) || EF.Functions.Glob(line.Master.FullName, pattern) ||
                (line.GarmentItem.RepairOrder.Comment != null && EF.Functions.Glob(line.GarmentItem.RepairOrder.Comment, pattern)));
        }
        var rows = await query.OrderBy(line => line.GarmentItem.RepairOrder.PlannedReadyAt)
            .Select(line => new MasterWorkItemViewModel
            {
                LineId = line.Id,
                OrderId = line.GarmentItem.RepairOrderId,
                ClientName = line.GarmentItem.RepairOrder.Client.FullName,
                GarmentDescription = line.GarmentItem.Description,
                ServiceName = line.RepairService.Name,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                PlannedReadyAt = line.GarmentItem.RepairOrder.PlannedReadyAt,
                OrderStatus = line.GarmentItem.RepairOrder.Status,
                IsStarted = line.IsStarted,
                IsCompleted = line.IsCompleted
            }).ToListAsync();
        WorkItems.Clear();
        foreach (var row in rows) WorkItems.Add(row);
        StartWorkCommand.RaiseCanExecuteChanged();
        CompleteWorkCommand.RaiseCanExecuteChanged();
        StatusMessage = $"Назначенных работ: {rows.Count(x => !x.IsCompleted)} незавершённых, {rows.Count(x => x.IsCompleted)} выполненных.";
    }

    private async Task StartWorkAsync(object? parameter)
    {
        if (parameter is not MasterWorkItemViewModel selected || _user.MasterId is null) return;
        await using var db = await _factory.CreateDbContextAsync();
        var line = await db.OrderServiceLines.Include(x => x.GarmentItem).ThenInclude(x => x.RepairOrder)
            .FirstOrDefaultAsync(x => x.Id == selected.LineId && x.MasterId == _user.MasterId.Value &&
                x.GarmentItem.RepairOrderId == selected.OrderId);
        if (line is null || line.IsStarted || line.IsCompleted ||
            line.GarmentItem.RepairOrder.Status is not (OrderStatus.Accepted or OrderStatus.InProgress))
        {
            await LoadAsync();
            StatusMessage = "Работу нельзя начать: она уже начата, не назначена вам или заказ закрыт.";
            return;
        }
        line.IsStarted = true;
        if (line.GarmentItem.RepairOrder.Status == OrderStatus.Accepted)
            line.GarmentItem.RepairOrder.Status = OrderStatus.InProgress;
        await db.SaveChangesAsync();
        await LoadAsync();
        StatusMessage = "Выбранная работа начата.";
    }

    private async Task CompleteWorkAsync(object? parameter)
    {
        if (parameter is not MasterWorkItemViewModel selected || _user.MasterId is null) return;
        await using var db = await _factory.CreateDbContextAsync();
        var line = await db.OrderServiceLines.Include(x => x.GarmentItem).ThenInclude(x => x.RepairOrder)
            .FirstOrDefaultAsync(x => x.Id == selected.LineId && x.MasterId == _user.MasterId.Value);
        if (line is null || !line.IsStarted || line.IsCompleted || line.GarmentItem.RepairOrder.Status != OrderStatus.InProgress)
        {
            await LoadAsync();
            StatusMessage = "Работу нельзя завершить в текущем состоянии.";
            return;
        }

        line.IsCompleted = true;
        line.CompletedAt = DateTime.UtcNow;
        var allLines = await db.OrderServiceLines.Where(x => x.GarmentItem.RepairOrderId == line.GarmentItem.RepairOrderId).ToListAsync();
        if (allLines.All(x => x.IsCompleted)) line.GarmentItem.RepairOrder.Status = OrderStatus.ReadyForPickup;
        await db.SaveChangesAsync();
        var savedMessage = line.GarmentItem.RepairOrder.Status == OrderStatus.ReadyForPickup
            ? "Все работы выполнены. Заказ готов к выдаче клиенту."
            : "Работа отмечена как выполненная.";
        await LoadAsync();
        StatusMessage = savedMessage;
    }
}
