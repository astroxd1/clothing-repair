using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public abstract class ViewModelBase : INotifyPropertyChanged
{
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private CancellationTokenSource? _scheduledRefresh;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected Task RunSerializedRefreshAsync(Func<Task> refresh) => RunSerializedAsync(refresh);

    protected void ScheduleRefresh(Func<Task> refresh, int delayMilliseconds = 250)
    {
        var next = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _scheduledRefresh, next);
        previous?.Cancel();
        _ = RefreshAfterDelayAsync(next, refresh, delayMilliseconds);
    }

    private async Task RefreshAfterDelayAsync(CancellationTokenSource source, Func<Task> refresh, int delayMilliseconds)
    {
        try
        {
            await Task.Delay(delayMilliseconds, source.Token);
            source.Token.ThrowIfCancellationRequested();
            await refresh();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            CommandErrorHub.Report(exception);
        }
        finally
        {
            Interlocked.CompareExchange(ref _scheduledRefresh, null, source);
            source.Dispose();
        }
    }

    private async Task RunSerializedAsync(Func<Task> refresh, CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            await refresh();
        }
        finally
        {
            _refreshLock.Release();
        }
    }
}

public static class CommandErrorHub
{
    public static event Action<Exception>? Error;
    public static void Report(Exception exception) => Error?.Invoke(exception);
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?>? _execute;
    private readonly Func<object?, Task>? _executeAsync;
    private readonly Func<object?, bool>? _canExecute;
    private bool _isExecuting;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute()) { }

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public RelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute()) { }

    public RelayCommand(Func<object?, Task> execute, Func<object?, bool>? canExecute = null)
    {
        _executeAsync = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute?.Invoke(parameter) ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        try
        {
            if (_executeAsync is null)
            {
                _execute?.Invoke(parameter);
                return;
            }

            _isExecuting = true;
            RaiseCanExecuteChanged();
            await _executeAsync(parameter);
        }
        catch (Exception exception)
        {
            CommandErrorHub.Report(exception);
        }
        finally
        {
            if (_isExecuting)
            {
                _isExecuting = false;
                RaiseCanExecuteChanged();
            }
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed record AuthenticatedUser(int Id, string UserName, UserRole Role, int? MasterId);

internal static class OrderNumberSearch
{
    public static bool TryParse(string searchText, out int orderId)
    {
        var candidate = searchText.Trim();
        if (candidate.StartsWith("заказ", StringComparison.CurrentCultureIgnoreCase))
            candidate = candidate["заказ".Length..].Trim();

        candidate = candidate.TrimStart('№', '#').Trim();
        return int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out orderId);
    }
}

internal static class SearchMatching
{
    // SQLite GLOB is case-sensitive, so include both cases for each Unicode letter.
    // Escape GLOB metacharacters to treat the user's input as literal text.
    public static string BuildPattern(string term)
    {
        var pattern = new StringBuilder("*");
        foreach (var rune in term.EnumerateRunes())
        {
            var upper = Rune.ToUpperInvariant(rune);
            var lower = Rune.ToLowerInvariant(rune);
            if (upper != lower)
                pattern.Append('[').Append(upper.ToString()).Append(lower.ToString()).Append(']');
            else if (rune.Value == '*') pattern.Append("[*]");
            else if (rune.Value == '?') pattern.Append("[?]");
            else if (rune.Value == '[') pattern.Append("[[]");
            else pattern.Append(rune.ToString());
        }
        return pattern.Append('*').ToString();
    }

    public static IQueryable<RepairOrder> FilterOrders(IQueryable<RepairOrder> query, string term)
    {
        if (term.Length == 0) return query;
        var pattern = BuildPattern(term);
        var hasNumber = OrderNumberSearch.TryParse(term, out var orderNumber);
        return query.Where(order => (hasNumber && order.Id == orderNumber) ||
            EF.Functions.Glob(order.Client.FullName, pattern) ||
            (order.Comment != null && EF.Functions.Glob(order.Comment, pattern)) ||
            order.Items.Any(item => EF.Functions.Glob(item.Description, pattern) ||
                (item.DefectDescription != null && EF.Functions.Glob(item.DefectDescription, pattern)) ||
                item.Services.Any(line => EF.Functions.Glob(line.RepairService.Name, pattern) ||
                    EF.Functions.Glob(line.Master.FullName, pattern))));
    }
}

public interface IPageViewModel
{
    string Title { get; }
    string Subtitle { get; }
    RelayCommand RefreshCommand { get; }
}

public sealed class NavigationItemViewModel(string title, IPageViewModel page) : ViewModelBase
{
    private bool _isSelected;
    public string Title { get; } = title;
    public IPageViewModel Page { get; } = page;
    public RelayCommand NavigateCommand { get; internal set; } = null!;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class OrderListItemViewModel
{
    public int Id { get; init; }
    public string ClientName { get; init; } = string.Empty;
    public DateTime AcceptedAt { get; init; }
    public DateTime PlannedReadyAt { get; init; }
    public OrderStatus Status { get; init; }
    public int ItemCount { get; init; }
    public decimal Total { get; set; }
    public string Number => $"Заказ №{Id:D5}";
    public string StatusLabel => Status switch
    {
        OrderStatus.Accepted => "Принят",
        OrderStatus.InProgress => "В работе",
        OrderStatus.ReadyForPickup => "Готов к выдаче",
        OrderStatus.Issued => "Выдан",
        OrderStatus.Cancelled => "Отменён",
        _ => "Неизвестно"
    };
}

public sealed class OrderDetailsViewModel
{
    public string Number { get; init; } = string.Empty;
    public string ClientName { get; init; } = string.Empty;
    public string ClientPhone { get; init; } = string.Empty;
    public DateTime AcceptedAt { get; init; }
    public DateTime PlannedReadyAt { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public string? Comment { get; init; }
    public string CommentText => string.IsNullOrWhiteSpace(Comment) ? "Комментарий не указан." : Comment;
    public string AcceptedDateLabel => $"Принят: {AcceptedAt:dd.MM.yyyy}";
    public string PlannedReadyDateLabel => $"Готовность: {PlannedReadyAt:dd.MM.yyyy}";
    public List<OrderDetailsItemViewModel> Items { get; init; } = [];
    public decimal Total => Items.SelectMany(item => item.Services).Sum(service => service.UnitPrice * service.Quantity);
}

public sealed class ClientInfoViewModel
{
    public string FullName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public string NotesDisplay => string.IsNullOrWhiteSpace(Notes) ? "Примечание не указано." : Notes;
    public DateTime CreatedAt { get; init; }
    public List<OrderListItemViewModel> Orders { get; init; } = [];
    public int OrderCount => Orders.Count;
}

public sealed class MasterInfoViewModel
{
    public string FullName { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? Login { get; init; }
    public bool IsActive { get; init; }
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "Не указан" : Phone;
    public string LoginDisplay => string.IsNullOrWhiteSpace(Login) ? "Нет учётной записи" : Login;
    public string ActivityLabel => IsActive ? "Активен" : "Отключён";
    public List<MasterWorkItemViewModel> Works { get; init; } = [];
    public int TotalWorkCount => Works.Count;
    public int CompletedWorkCount => Works.Count(x => x.IsCompleted);
    public int OpenWorkCount => Works.Count(x => !x.IsCompleted &&
        x.OrderStatus is OrderStatus.Accepted or OrderStatus.InProgress);
}

public sealed class OrderDetailsItemViewModel
{
    public string Description { get; init; } = string.Empty;
    public string? DefectDescription { get; init; }
    public string DefectDisplay => string.IsNullOrWhiteSpace(DefectDescription)
        ? "Пожелание не указано."
        : DefectDescription;
    public List<OrderDetailsServiceViewModel> Services { get; init; } = [];
}

public sealed class OrderDetailsServiceViewModel
{
    public string ServiceName { get; init; } = string.Empty;
    public string MasterName { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal Amount => UnitPrice * Quantity;
    public string MasterLabel => $"Мастер: {MasterName}";
    public string WorkStatusLabel { get; init; } = string.Empty;
}

public sealed class OrderDraftItemViewModel(string description, string? defectDescription) : ViewModelBase
{
    public string Description { get; } = description;
    public string? DefectDescription { get; } = defectDescription;
    public ObservableCollection<OrderServiceDraft> Services { get; } = new();
}

public sealed record OrderServiceDraft(RepairService Service, Master Master, int Quantity, decimal UnitPrice)
{
    public string DisplayText => $"{Service.Name} — {Master.FullName}, {Quantity} × {UnitPrice:N2} руб.";
}

public sealed class MasterWorkItemViewModel
{
    public int LineId { get; init; }
    public int OrderId { get; init; }
    public string OrderNumber => $"Заказ №{OrderId:D5}";
    public string ClientName { get; init; } = string.Empty;
    public string GarmentDescription { get; init; } = string.Empty;
    public string ServiceName { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public DateTime PlannedReadyAt { get; init; }
    public OrderStatus OrderStatus { get; init; }
    public bool IsStarted { get; init; }
    public bool IsCompleted { get; init; }
    public bool CanStartWork => !IsStarted && !IsCompleted && OrderStatus is OrderStatus.Accepted or OrderStatus.InProgress;
    public bool CanCompleteWork => IsStarted && !IsCompleted && OrderStatus == OrderStatus.InProgress;
    public bool HasUnavailableAction => !IsCompleted && OrderStatus != OrderStatus.Accepted && OrderStatus != OrderStatus.InProgress;
    public int WorkStateSortOrder => IsCompleted ? 2 : IsStarted ? 1 : 0;
    public string WorkStateLabel => IsCompleted ? "Готово" :
        OrderStatus is not (OrderStatus.Accepted or OrderStatus.InProgress) ? "Закрыта" :
        IsStarted ? "В работе" : "Ожидает";
    public string OrderStatusLabel => OrderStatus switch
    {
        OrderStatus.Accepted => "Принят",
        OrderStatus.InProgress => "В работе",
        OrderStatus.ReadyForPickup => "Готов к выдаче",
        _ => OrderStatus.ToString()
    };
}
