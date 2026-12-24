using ClothingRepair.App.Data;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class AppRootViewModel : ViewModelBase
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private object _currentViewModel;

    public AppRootViewModel(IDbContextFactory<AppDbContext> factory)
    {
        _factory = factory;
        _currentViewModel = CreateLogin();
    }

    public object CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    private LoginViewModel CreateLogin()
    {
        var viewModel = new LoginViewModel(_factory);
        viewModel.LoginSucceeded += user => CurrentViewModel = new ShellViewModel(_factory, user, Logout);
        return viewModel;
    }

    private void Logout() => CurrentViewModel = CreateLogin();
}
