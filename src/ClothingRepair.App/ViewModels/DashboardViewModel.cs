using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class DashboardViewModel : ViewModelBase, IPageViewModel
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly AuthenticatedUser? _user;
    private int _activeOrders;
    private int _readyOrders;
    private int _totalOrders;
    private int _overdueOrders;
    private int _clientCount;
    private int _unfinishedJobs;
    private string _statusMessage = "";
    private string _searchText = string.Empty;
    private string _statusFilter = "all";

    public DashboardViewModel(IDbContextFactory<AppDbContext> factory, AuthenticatedUser? user = null)
    {
        _factory = factory;
        _user = user;
        RefreshCommand = new RelayCommand(RefreshDataAsync);
    }

    private bool IsMasterOverview => _user is { Role: UserRole.Master, MasterId: not null };
    public string Title => IsMasterOverview ? "Обзор мастера" : "Обзор ателье";
    public string Subtitle => IsMasterOverview
        ? "Ваши заказы, сроки и результаты работы."
        : "Текущее состояние заказов и работ.";
    public string TotalOrdersLabel => IsMasterOverview ? "МОИ ЗАКАЗЫ" : "ВСЕГО ЗАКАЗОВ";
    public string TotalOrdersHint => IsMasterOverview ? "с назначенными вам работами" : "за всё время";
    public string ActiveOrdersLabel => IsMasterOverview ? "РАБОТ В РАБОТЕ" : "АКТИВНЫЕ ЗАКАЗЫ";
    public string ActiveOrdersHint => IsMasterOverview ? "можно продолжить выполнение" : "приняты или выполняются";
    public string ReadyOrdersLabel => IsMasterOverview ? "ГОТОВО В ЭТОМ МЕСЯЦЕ" : "ГОТОВЫ К ВЫДАЧЕ";
    public string ReadyOrdersHint => IsMasterOverview ? "работ завершено" : "ожидают клиента";
    public string OverdueOrdersLabel => IsMasterOverview ? "ПРОСРОЧЕНО" : "ПРОСРОЧЕНО";
    public string OverdueOrdersHint => IsMasterOverview ? "незавершённых назначенных работ" : "не закрыты после срока";
    public string ClientCountLabel => IsMasterOverview ? "МОИ КЛИЕНТЫ" : "КЛИЕНТЫ";
    public string ClientCountHint => IsMasterOverview ? "в назначенных заказах" : "в базе ателье";
    public string UnfinishedJobsLabel => IsMasterOverview ? "ОТКРЫТЫЕ РАБОТЫ" : "НЕЗАВЕРШЁННЫЕ РАБОТЫ";
    public string UnfinishedJobsHint => IsMasterOverview ? "ожидают выполнения" : "назначены мастерам";
    public string OrdersHeading => IsMasterOverview ? "Мои заказы" : "Заказы";
    public string OrdersDescription => IsMasterOverview
        ? "Заказы, в которых вам назначены работы. Нажмите на заголовок столбца для сортировки."
        : "Последние заказы и их сроки. Нажмите на заголовок столбца для сортировки.";
    public string SearchToolTip => IsMasterOverview
        ? "Поиск по номеру заказа, клиенту или примечанию"
        : "Поиск по номеру, клиенту или примечанию";
    public RelayCommand RefreshCommand { get; }
    public ObservableCollection<OrderListItemViewModel> Orders { get; } = new();
    public int ActiveOrders { get => _activeOrders; private set => SetProperty(ref _activeOrders, value); }
    public int ReadyOrders { get => _readyOrders; private set => SetProperty(ref _readyOrders, value); }
    public int TotalOrders { get => _totalOrders; private set => SetProperty(ref _totalOrders, value); }
    public int OverdueOrders { get => _overdueOrders; private set => SetProperty(ref _overdueOrders, value); }
    public int ClientCount { get => _clientCount; private set => SetProperty(ref _clientCount, value); }
    public int UnfinishedJobs { get => _unfinishedJobs; private set => SetProperty(ref _unfinishedJobs, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ScheduleRefresh(RefreshDataAsync); } }
    public string StatusFilter { get => _statusFilter; set { if (SetProperty(ref _statusFilter, value)) ScheduleRefresh(RefreshDataAsync, 0); } }

    private Task RefreshDataAsync() => RunSerializedRefreshAsync(LoadAsync);

    private async Task LoadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        if (IsMasterOverview)
        {
            var assignedMasterId = _user!.MasterId!.Value;
            var assignments = db.OrderServiceLines.AsNoTracking().Where(x => x.MasterId == assignedMasterId);
            TotalOrders = await assignments.Select(x => x.GarmentItem.RepairOrderId).Distinct().CountAsync();
            ActiveOrders = await assignments.CountAsync(x => x.IsStarted && !x.IsCompleted &&
                x.GarmentItem.RepairOrder.Status == OrderStatus.InProgress);
            var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).ToUniversalTime();
            ReadyOrders = await assignments.CountAsync(x => x.IsCompleted && x.CompletedAt >= monthStart);
            OverdueOrders = await assignments.CountAsync(x => !x.IsCompleted &&
                x.GarmentItem.RepairOrder.PlannedReadyAt < DateTime.Today &&
                x.GarmentItem.RepairOrder.Status != OrderStatus.Issued &&
                x.GarmentItem.RepairOrder.Status != OrderStatus.Cancelled);
            ClientCount = await assignments.Select(x => x.GarmentItem.RepairOrder.ClientId).Distinct().CountAsync();
            UnfinishedJobs = await assignments.CountAsync(x => !x.IsCompleted &&
                x.GarmentItem.RepairOrder.Status != OrderStatus.Issued &&
                x.GarmentItem.RepairOrder.Status != OrderStatus.Cancelled);
        }
        else
        {
            ActiveOrders = await db.Orders.CountAsync(x => x.Status == OrderStatus.Accepted || x.Status == OrderStatus.InProgress);
            ReadyOrders = await db.Orders.CountAsync(x => x.Status == OrderStatus.ReadyForPickup);
            TotalOrders = await db.Orders.CountAsync();
            OverdueOrders = await db.Orders.CountAsync(x => x.PlannedReadyAt < DateTime.Today &&
                x.Status != OrderStatus.Issued && x.Status != OrderStatus.Cancelled);
            ClientCount = await db.Clients.CountAsync();
            UnfinishedJobs = await db.OrderServiceLines.CountAsync(x => !x.IsCompleted &&
                x.GarmentItem.RepairOrder.Status != OrderStatus.Issued && x.GarmentItem.RepairOrder.Status != OrderStatus.Cancelled);
        }

        var term = SearchText.Trim();
        var query = db.Orders.AsNoTracking().AsQueryable();
        int? masterId = null;
        if (IsMasterOverview)
        {
            masterId = _user!.MasterId!.Value;
            query = query.Where(o => o.Items.Any(item => item.Services.Any(line => line.MasterId == masterId.Value)));
        }
        if (StatusFilter != "all" && Enum.TryParse<OrderStatus>(StatusFilter, out var status))
            query = query.Where(o => o.Status == status);
        query = SearchMatching.FilterOrders(query, term);

        var rows = await query.OrderByDescending(o => o.AcceptedAt)
            .Select(o => new OrderListItemViewModel
            {
                Id = o.Id,
                ClientName = o.Client.FullName,
                AcceptedAt = o.AcceptedAt,
                PlannedReadyAt = o.PlannedReadyAt,
                Status = o.Status,
                ItemCount = o.Items.Count
            }).Take(100).ToListAsync();
        var ids = rows.Select(x => x.Id).ToArray();
        var amountQuery = db.OrderServiceLines.AsNoTracking()
            .Where(x => ids.Contains(x.GarmentItem.RepairOrderId));
        if (masterId.HasValue) amountQuery = amountQuery.Where(x => x.MasterId == masterId.Value);
        var amounts = ids.Length == 0 ? [] : await amountQuery
            .Select(x => new { OrderId = x.GarmentItem.RepairOrderId, x.UnitPrice, x.Quantity }).ToListAsync();
        foreach (var row in rows) row.Total = amounts.Where(x => x.OrderId == row.Id).Sum(x => x.UnitPrice * x.Quantity);
        Orders.Clear();
        foreach (var row in rows) Orders.Add(row);

        StatusMessage = IsMasterOverview
            ? $"Показано заказов: {rows.Count}. Назначенных работ: {UnfinishedJobs} незавершённых."
            : $"Показано заказов: {rows.Count}.";
    }
}
