namespace ClothingRepair.App.Domain;

public sealed class Client
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<RepairOrder> Orders { get; set; } = new List<RepairOrder>();
}

public sealed class GarmentItem
{
    public int Id { get; set; }
    public int RepairOrderId { get; set; }
    public RepairOrder RepairOrder { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public string? DefectDescription { get; set; }
    public ICollection<OrderServiceLine> Services { get; set; } = new List<OrderServiceLine>();
}

public sealed class Master
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<OrderServiceLine> AssignedLines { get; set; } = new List<OrderServiceLine>();
    public UserAccount? Account { get; set; }
}

public sealed class OrderServiceLine
{
    public int Id { get; set; }
    public int GarmentItemId { get; set; }
    public GarmentItem GarmentItem { get; set; } = null!;
    public int RepairServiceId { get; set; }
    public RepairService RepairService { get; set; } = null!;
    public int MasterId { get; set; }
    public Master Master { get; set; } = null!;
    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public bool IsStarted { get; set; }
    public bool IsCompleted { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public enum OrderStatus
{
    Accepted = 0,
    InProgress = 1,
    ReadyForPickup = 2,
    Issued = 3,
    Cancelled = 4
}

public sealed class RepairOrder
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public Client Client { get; set; } = null!;
    public DateTime AcceptedAt { get; set; } = DateTime.UtcNow;
    public DateTime PlannedReadyAt { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Accepted;
    public string? Comment { get; set; }
    public int CreatedByUserId { get; set; }
    public UserAccount CreatedBy { get; set; } = null!;
    public ICollection<GarmentItem> Items { get; set; } = new List<GarmentItem>();
}

/// <summary>Builder паттерн: пошагово собирает заказ с изделиями и работами.</summary>
public sealed class RepairOrderBuilder
{
    private readonly RepairOrder _order;
    private GarmentItem? _currentGarment;

    public RepairOrderBuilder(Client client, UserAccount creator, DateTime plannedReadyAt, string? comment)
    {
        if (comment is not null && comment.Trim().Length > 800)
            throw new InvalidOperationException("Примечание к заказу не должно быть длиннее 800 символов.");

        _order = new RepairOrder
        {
            Client = client,
            CreatedBy = creator,
            AcceptedAt = DateTime.UtcNow,
            PlannedReadyAt = plannedReadyAt,
            Status = OrderStatus.Accepted,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim()
        };
    }

    public RepairOrderBuilder AddGarment(string description, string? defectDescription)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new InvalidOperationException("Укажите изделие.");
        if (description.Trim().Length > 160 ||
            (defectDescription is not null && defectDescription.Trim().Length > 600))
            throw new InvalidOperationException("Описание изделия ограничено 160, а дефект или пожелание — 600 символами.");

        _currentGarment = new GarmentItem
        {
            Description = description.Trim(),
            DefectDescription = string.IsNullOrWhiteSpace(defectDescription) ? null : defectDescription.Trim()
        };
        _order.Items.Add(_currentGarment);
        return this;
    }

    public RepairOrderBuilder AddService(RepairService service, Master master, int quantity, decimal unitPrice)
    {
        if (_currentGarment is null)
            throw new InvalidOperationException("Сначала добавьте изделие.");
        if (quantity < 1)
            throw new InvalidOperationException("Количество должно быть больше нуля.");
        if (unitPrice < 0)
            throw new InvalidOperationException("Цена не может быть отрицательной.");

        _currentGarment.Services.Add(new OrderServiceLine
        {
            RepairService = service,
            Master = master,
            Quantity = quantity,
            UnitPrice = unitPrice
        });
        return this;
    }

    public RepairOrder Build()
    {
        if (_order.Items.Count == 0 || _order.Items.Any(item => item.Services.Count == 0))
            throw new InvalidOperationException("У каждого изделия должна быть хотя бы одна назначенная услуга.");
        if (_order.PlannedReadyAt.Date < _order.AcceptedAt.Date)
            throw new InvalidOperationException("Плановая дата готовности не может быть раньше даты приёма.");
        return _order;
    }
}

public sealed class RepairService
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal BasePrice { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<OrderServiceLine> OrderLines { get; set; } = new List<OrderServiceLine>();
}

public sealed class UserAccount
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public int? MasterId { get; set; }
    public Master? Master { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<RepairOrder> CreatedOrders { get; set; } = new List<RepairOrder>();
}

public enum UserRole
{
    Administrator = 0,
    Master = 1
}
