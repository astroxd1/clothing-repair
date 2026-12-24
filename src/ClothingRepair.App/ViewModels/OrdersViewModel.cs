using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class OrdersViewModel : ViewModelBase, IPageViewModel
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly AuthenticatedUser _user;
    private OrderListItemViewModel? _selectedOrder;
    private Client? _selectedClient;
    private RepairService? _selectedService;
    private Master? _selectedMaster;
    private OrderDraftItemViewModel? _selectedDraftItem;
    private OrderServiceDraft? _selectedDraftService;
    private string _searchText = string.Empty;
    private string _statusFilter = "all";
    private string _itemDescription = string.Empty;
    private string _defectDescription = string.Empty;
    private string _comment = string.Empty;
    private string _statusMessage = "";
    private string _draftSummary = "Изделий: 0 · Сумма: 0,00 ₽";
    private OrderDetailsViewModel? _orderDetails;
    private bool _hasSelectedDraftItem;
    private DateTime? _plannedReadyAt = DateTime.Today.AddDays(7);
    private int _quantity = 1;
    private decimal _unitPrice;
    private bool _isEditorOpen;
    private bool _isOrderDetailsOpen;
    private bool _canCancelOrder;
    private bool _canIssueOrder;

    public OrdersViewModel(IDbContextFactory<AppDbContext> factory, AuthenticatedUser user)
    {
        _factory = factory;
        _user = user;
        RefreshCommand = new RelayCommand(RefreshDataAsync);
        NewOrderCommand = new RelayCommand(OpenNewOrder);
        CloseEditorCommand = new RelayCommand(() => IsEditorOpen = false);
        ViewOrderDetailsCommand = new RelayCommand(ViewOrderDetailsAsync, () => SelectedOrder is not null);
        CloseOrderDetailsCommand = new RelayCommand(() => IsOrderDetailsOpen = false);
        AddGarmentCommand = new RelayCommand(AddGarment);
        RemoveGarmentCommand = new RelayCommand(RemoveGarment, () => SelectedDraftItem is not null);
        AddServiceCommand = new RelayCommand(AddService,
            () => SelectedDraftItem is not null && SelectedService is not null && SelectedMaster is not null);
        RemoveServiceCommand = new RelayCommand(RemoveService, () => SelectedDraftService is not null);
        SaveOrderCommand = new RelayCommand(SaveOrderAsync);
        CancelOrderCommand = new RelayCommand(() => ChangeStatusAsync(OrderStatus.Cancelled),
            () => SelectedOrder is { Status: OrderStatus.Accepted or OrderStatus.InProgress or OrderStatus.ReadyForPickup });
        IssueOrderCommand = new RelayCommand(() => ChangeStatusAsync(OrderStatus.Issued),
            () => SelectedOrder is { Status: OrderStatus.ReadyForPickup });
    }

    public string Title => "Заказы";
    public string Subtitle => "Создайте заказ с клиентом, изделиями и назначенными работами.";
    public ObservableCollection<OrderListItemViewModel> Orders { get; } = new();
    public ObservableCollection<Client> Clients { get; } = new();
    public ObservableCollection<RepairService> Services { get; } = new();
    public ObservableCollection<Master> Masters { get; } = new();
    public ObservableCollection<OrderDraftItemViewModel> DraftItems { get; } = new();
    public RelayCommand RefreshCommand { get; }
    public RelayCommand NewOrderCommand { get; }
    public RelayCommand CloseEditorCommand { get; }
    public RelayCommand ViewOrderDetailsCommand { get; }
    public RelayCommand CloseOrderDetailsCommand { get; }
    public RelayCommand AddGarmentCommand { get; }
    public RelayCommand RemoveGarmentCommand { get; }
    public RelayCommand AddServiceCommand { get; }
    public RelayCommand RemoveServiceCommand { get; }
    public RelayCommand SaveOrderCommand { get; }
    public RelayCommand CancelOrderCommand { get; }
    public RelayCommand IssueOrderCommand { get; }
    public bool CanCancelOrder { get => _canCancelOrder; private set => SetProperty(ref _canCancelOrder, value); }
    public bool CanIssueOrder { get => _canIssueOrder; private set => SetProperty(ref _canIssueOrder, value); }
    public OrderListItemViewModel? SelectedOrder
    {
        get => _selectedOrder;
        set
        {
            if (SetProperty(ref _selectedOrder, value))
            {
                CanCancelOrder = value is { Status: OrderStatus.Accepted or OrderStatus.InProgress or OrderStatus.ReadyForPickup };
                CanIssueOrder = value is { Status: OrderStatus.ReadyForPickup };
                ViewOrderDetailsCommand.RaiseCanExecuteChanged();
                CancelOrderCommand.RaiseCanExecuteChanged();
                IssueOrderCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public Client? SelectedClient { get => _selectedClient; set => SetProperty(ref _selectedClient, value); }
    public RepairService? SelectedService
    {
        get => _selectedService;
        set
        {
            if (SetProperty(ref _selectedService, value))
            {
                if (value is not null) UnitPrice = value.BasePrice;
                AddServiceCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public Master? SelectedMaster
    {
        get => _selectedMaster;
        set { if (SetProperty(ref _selectedMaster, value)) AddServiceCommand.RaiseCanExecuteChanged(); }
    }
    public OrderDraftItemViewModel? SelectedDraftItem
    {
        get => _selectedDraftItem;
        set
        {
            if (SetProperty(ref _selectedDraftItem, value))
            {
                HasSelectedDraftItem = value is not null;
                SelectedDraftService = null;
                RemoveGarmentCommand.RaiseCanExecuteChanged();
                AddServiceCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public OrderServiceDraft? SelectedDraftService
    {
        get => _selectedDraftService;
        set { if (SetProperty(ref _selectedDraftService, value)) RemoveServiceCommand.RaiseCanExecuteChanged(); }
    }
    public bool HasSelectedDraftItem { get => _hasSelectedDraftItem; private set => SetProperty(ref _hasSelectedDraftItem, value); }
    public string DraftSummary { get => _draftSummary; private set => SetProperty(ref _draftSummary, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ScheduleRefresh(RefreshDataAsync); } }
    public string StatusFilter { get => _statusFilter; set { if (SetProperty(ref _statusFilter, value)) ScheduleRefresh(RefreshDataAsync, 0); } }
    public string ItemDescription { get => _itemDescription; set => SetProperty(ref _itemDescription, value); }
    public string DefectDescription { get => _defectDescription; set => SetProperty(ref _defectDescription, value); }
    public string Comment { get => _comment; set => SetProperty(ref _comment, value); }
    public DateTime? PlannedReadyAt { get => _plannedReadyAt; set => SetProperty(ref _plannedReadyAt, value); }
    public int Quantity { get => _quantity; set => SetProperty(ref _quantity, value); }
    public decimal UnitPrice { get => _unitPrice; set => SetProperty(ref _unitPrice, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public bool IsEditorOpen { get => _isEditorOpen; private set => SetProperty(ref _isEditorOpen, value); }
    public bool IsOrderDetailsOpen { get => _isOrderDetailsOpen; private set => SetProperty(ref _isOrderDetailsOpen, value); }
    public OrderDetailsViewModel? OrderDetails { get => _orderDetails; private set => SetProperty(ref _orderDetails, value); }

    private Task RefreshDataAsync() => RunSerializedRefreshAsync(LoadAsync);

    private async Task ViewOrderDetailsAsync()
    {
        if (SelectedOrder is not { } selected) return;

        await using var db = await _factory.CreateDbContextAsync();
        var order = await db.Orders.AsNoTracking().AsSplitQuery()
            .Include(x => x.Client)
            .Include(x => x.Items).ThenInclude(x => x.Services).ThenInclude(x => x.RepairService)
            .Include(x => x.Items).ThenInclude(x => x.Services).ThenInclude(x => x.Master)
            .FirstOrDefaultAsync(x => x.Id == selected.Id);
        if (order is null)
        {
            StatusMessage = "Заказ не найден. Обновите список.";
            return;
        }

        var items = order.Items.OrderBy(x => x.Id).Select(item => new OrderDetailsItemViewModel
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
        }).ToList();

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
            Items = items
        };
        IsOrderDetailsOpen = true;
    }

    private async Task LoadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        Clients.Clear();
        foreach (var client in await db.Clients.AsNoTracking().OrderBy(x => x.FullName).ToListAsync()) Clients.Add(client);
        Services.Clear();
        foreach (var service in await db.Services.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync()) Services.Add(service);
        Masters.Clear();
        foreach (var master in await db.Masters.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.FullName).ToListAsync()) Masters.Add(master);

        var term = SearchText.Trim();
        var query = db.Orders.AsNoTracking().AsQueryable();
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
            }).ToListAsync();

        var ids = rows.Select(x => x.Id).ToArray();
        var amounts = ids.Length == 0 ? [] : await db.OrderServiceLines.AsNoTracking()
            .Where(x => ids.Contains(x.GarmentItem.RepairOrderId))
            .Select(x => new { OrderId = x.GarmentItem.RepairOrderId, x.UnitPrice, x.Quantity }).ToListAsync();
        foreach (var row in rows) row.Total = amounts.Where(x => x.OrderId == row.Id).Sum(x => x.UnitPrice * x.Quantity);

        Orders.Clear();
        foreach (var row in rows) Orders.Add(row);
        SelectedOrder = null;
        StatusMessage = $"Заказов в списке: {rows.Count}.";
    }

    private void AddGarment()
    {
        if (string.IsNullOrWhiteSpace(ItemDescription)) { StatusMessage = "Укажите название изделия."; return; }
        if (ItemDescription.Trim().Length > 160 || DefectDescription.Trim().Length > 600)
        { StatusMessage = "Максимальная длина: описание изделия — 160, дефект или пожелание — 600 символов."; return; }
        var garment = new OrderDraftItemViewModel(ItemDescription.Trim(),
            string.IsNullOrWhiteSpace(DefectDescription) ? null : DefectDescription.Trim());
        DraftItems.Add(garment);
        SelectedDraftItem = garment;
        ItemDescription = DefectDescription = string.Empty;
        UpdateDraftSummary();
        StatusMessage = "Изделие добавлено. Теперь назначьте ему одну или несколько услуг.";
    }

    private void RemoveGarment()
    {
        if (SelectedDraftItem is null) return;
        DraftItems.Remove(SelectedDraftItem);
        SelectedDraftItem = DraftItems.FirstOrDefault();
        UpdateDraftSummary();
        StatusMessage = "Изделие удалено.";
    }

    private void AddService()
    {
        if (SelectedDraftItem is null) { StatusMessage = "Сначала выберите изделие в черновике."; return; }
        if (SelectedService is null || SelectedMaster is null) { StatusMessage = "Выберите услугу и мастера."; return; }
        if (Quantity < 1 || UnitPrice < 0) { StatusMessage = "Количество должно быть положительным, цена — неотрицательной."; return; }
        var work = new OrderServiceDraft(SelectedService, SelectedMaster, Quantity,
            decimal.Round(UnitPrice, 2, MidpointRounding.AwayFromZero));
        SelectedDraftItem.Services.Add(work);
        SelectedDraftService = work;
        UpdateDraftSummary();
        StatusMessage = "Работа назначена выбранному изделию.";
    }

    private void RemoveService()
    {
        if (SelectedDraftItem is not null && SelectedDraftService is not null)
        {
            SelectedDraftItem.Services.Remove(SelectedDraftService);
            SelectedDraftService = null;
            UpdateDraftSummary();
            StatusMessage = "Работа удалена.";
        }
    }

    private void UpdateDraftSummary()
    {
        var total = DraftItems.SelectMany(item => item.Services)
            .Sum(work => work.Quantity * work.UnitPrice);
        DraftSummary = $"Изделий: {DraftItems.Count} · Сумма: {total:N2} ₽";
    }

    private async Task SaveOrderAsync()
    {
        if (SelectedClient is null) { StatusMessage = "Выберите клиента."; return; }
        if (PlannedReadyAt is null || PlannedReadyAt.Value.Date < DateTime.Today)
        { StatusMessage = "Укажите плановую дату готовности не раньше сегодняшнего дня."; return; }
        if (Comment.Trim().Length > 800)
        { StatusMessage = "Примечание к заказу не должно быть длиннее 800 символов."; return; }
        if (DraftItems.Count == 0)
        { StatusMessage = "Добавьте изделие, затем назначьте ему работу и мастера."; return; }
        var itemWithoutWork = DraftItems.FirstOrDefault(item => item.Services.Count == 0);
        if (itemWithoutWork is not null)
        {
            StatusMessage = $"Для изделия «{itemWithoutWork.Description}» добавьте хотя бы одну работу: выберите услугу и мастера, затем нажмите «Добавить».";
            return;
        }

        StatusMessage = "Сохраняю заказ…";

        await using var db = await _factory.CreateDbContextAsync();
        var client = await db.Clients.FindAsync(SelectedClient.Id);
        var creator = await db.UserAccounts.FindAsync(_user.Id);
        if (client is null || creator is null) { StatusMessage = "Клиент или учётная запись не найдены. Обновите данные."; return; }

        var serviceIds = DraftItems.SelectMany(x => x.Services).Select(x => x.Service.Id).Distinct().ToArray();
        var masterIds = DraftItems.SelectMany(x => x.Services).Select(x => x.Master.Id).Distinct().ToArray();
        var services = await db.Services.Where(x => serviceIds.Contains(x.Id) && x.IsActive).ToDictionaryAsync(x => x.Id);
        var masters = await db.Masters.Where(x => masterIds.Contains(x.Id) && x.IsActive).ToDictionaryAsync(x => x.Id);
        if (services.Count != serviceIds.Length || masters.Count != masterIds.Length)
        { StatusMessage = "Одна из выбранных услуг или мастеров больше недоступна. Обновите список."; return; }

        var builder = new RepairOrderBuilder(client, creator, PlannedReadyAt.Value.Date, Comment);
        foreach (var item in DraftItems)
        {
            builder.AddGarment(item.Description, item.DefectDescription);
            foreach (var work in item.Services)
                builder.AddService(services[work.Service.Id], masters[work.Master.Id], work.Quantity, work.UnitPrice);
        }
        db.Orders.Add(builder.Build());
        await db.SaveChangesAsync();
        IsEditorOpen = false;
        DraftItems.Clear();
        SelectedDraftItem = null;
        SelectedDraftService = null;
        SelectedClient = null;
        PlannedReadyAt = DateTime.Today.AddDays(7);
        Comment = string.Empty;
        UpdateDraftSummary();
        await LoadAsync();
        StatusMessage = "Заказ создан и сохранён.";
    }

    private void OpenNewOrder()
    {
        IsOrderDetailsOpen = false;
        DraftItems.Clear();
        SelectedDraftItem = null;
        SelectedDraftService = null;
        SelectedClient = null;
        ItemDescription = DefectDescription = Comment = string.Empty;
        Quantity = 1;
        SelectedService = Services.FirstOrDefault();
        SelectedMaster = Masters.FirstOrDefault();
        UnitPrice = SelectedService?.BasePrice ?? 0;
        PlannedReadyAt = DateTime.Today.AddDays(7);
        UpdateDraftSummary();
        StatusMessage = "Выберите клиента, добавьте изделия и назначьте хотя бы одну работу каждому.";
        IsEditorOpen = true;
    }

    private async Task ChangeStatusAsync(OrderStatus target)
    {
        if (SelectedOrder is null) return;
        await using var db = await _factory.CreateDbContextAsync();
        var order = await db.Orders.FindAsync(SelectedOrder.Id);
        if (order is null) { StatusMessage = "Заказ не найден. Обновите список."; return; }
        var allowed = target == OrderStatus.Cancelled && order.Status is OrderStatus.Accepted or OrderStatus.InProgress or OrderStatus.ReadyForPickup
            || target == OrderStatus.Issued && order.Status == OrderStatus.ReadyForPickup;
        if (!allowed) { StatusMessage = "Для заказа такой переход статуса недопустим."; return; }
        order.Status = target;
        await db.SaveChangesAsync();
        await LoadAsync();
        StatusMessage = target == OrderStatus.Issued ? "Заказ отмечен как выданный." : "Заказ отменён.";
    }
}
