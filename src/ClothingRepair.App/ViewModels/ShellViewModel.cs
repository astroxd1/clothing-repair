using System.Collections.ObjectModel;
using ClothingRepair.App.Data;
using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class ShellViewModel : ViewModelBase
{
    private readonly Action _logout;
    private object _currentPage;
    private NavigationItemViewModel? _selectedNavigationItem;

    public ShellViewModel(IDbContextFactory<AppDbContext> factory, AuthenticatedUser user, Action logout)
    {
        _logout = logout;
        UserName = user.UserName;
        RoleLabel = user.Role == UserRole.Administrator ? "Администратор" : "Мастер";
        LogoutCommand = new RelayCommand(() => _logout());

        var pages = new List<NavigationItemViewModel>();
        if (user.Role == UserRole.Administrator)
        {
            pages.Add(new("Обзор", new DashboardViewModel(factory)));
            pages.Add(new("Заказы", new OrdersViewModel(factory, user)));
            pages.Add(new("Клиенты", new ClientsViewModel(factory)));
            pages.Add(new("Услуги", new CatalogViewModel(factory)));
            pages.Add(new("Мастера", new TeamViewModel(factory)));
        }
        else if (user.MasterId is not null)
        {
            pages.Add(new("Обзор", new DashboardViewModel(factory, user)));
            pages.Add(new("Заказы", new MasterWorkViewModel(factory, user)));
        }

        NavigationItems = new ObservableCollection<NavigationItemViewModel>(pages);
        foreach (var item in pages)
            item.NavigateCommand = new RelayCommand(() => Navigate(item));

        _currentPage = pages[0].Page;
        _selectedNavigationItem = pages[0];
        _selectedNavigationItem.IsSelected = true;
        ((IPageViewModel)_currentPage).RefreshCommand.Execute(null);
    }

    public string UserName { get; }
    public string RoleLabel { get; }
    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }
    public RelayCommand LogoutCommand { get; }

    public object CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    private void Navigate(NavigationItemViewModel item)
    {
        if (_selectedNavigationItem is not null) _selectedNavigationItem.IsSelected = false;
        _selectedNavigationItem = item;
        item.IsSelected = true;
        CurrentPage = item.Page;
        item.Page.RefreshCommand.Execute(null);
    }
}
