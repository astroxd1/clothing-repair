using ClothingRepair.App.Data;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.ViewModels;

public sealed class LoginViewModel : ViewModelBase
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private AuthenticatedUser? _pendingUser;
    private string _userName = string.Empty;
    private string _password = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _requiresPasswordChange;

    public LoginViewModel(IDbContextFactory<AppDbContext> factory)
    {
        _factory = factory;
        ChangePasswordCommand = new RelayCommand(ChangePasswordAsync);
    }

    public event Action<AuthenticatedUser>? LoginSucceeded;
    public RelayCommand ChangePasswordCommand { get; }
    public string UserName { get => _userName; set => SetProperty(ref _userName, value); }
    public string Password { get => _password; set => SetProperty(ref _password, value); }
    public string NewPassword { get => _newPassword; set => SetProperty(ref _newPassword, value); }
    public string ConfirmPassword { get => _confirmPassword; set => SetProperty(ref _confirmPassword, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public bool RequiresPasswordChange
    {
        get => _requiresPasswordChange;
        private set => SetProperty(ref _requiresPasswordChange, value);
    }

    public async Task LoginAsync()
    {
        var normalizedUserName = UserName.Trim().ToLowerInvariant();
        var password = Password;
        if (normalizedUserName.Length == 0 || password.Length == 0)
        {
            StatusMessage = "Введите логин и пароль.";
            return;
        }

        StatusMessage = "Проверяю логин и пароль…";
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var account = await db.UserAccounts.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserName.ToLower() == normalizedUserName && x.IsActive);

            if (account is null || !string.Equals(password, account.Password, StringComparison.Ordinal))
            {
                Password = string.Empty;
                StatusMessage = "Неверный логин или пароль.";
                return;
            }

            _pendingUser = new AuthenticatedUser(account.Id, account.UserName, account.Role, account.MasterId);
            Password = string.Empty;
            if (account.MustChangePassword)
            {
                RequiresPasswordChange = true;
                StatusMessage = "Задайте новый пароль, чтобы продолжить.";
                return;
            }

            StatusMessage = "Вход выполнен.";
            LoginSucceeded?.Invoke(_pendingUser);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Ошибка входа: {exception.Message}";
        }
    }

    private async Task ChangePasswordAsync()
    {
        if (_pendingUser is null) return;
        if (NewPassword.Length < 8)
        {
            StatusMessage = "Пароль должен содержать не менее 8 символов.";
            return;
        }
        if (NewPassword.Length > 128)
        {
            StatusMessage = "Пароль не должен быть длиннее 128 символов.";
            return;
        }
        if (NewPassword != ConfirmPassword)
        {
            StatusMessage = "Пароли не совпадают.";
            return;
        }

        await using var db = await _factory.CreateDbContextAsync();
        var account = await db.UserAccounts.FirstOrDefaultAsync(x => x.Id == _pendingUser.Id && x.IsActive);
        if (account is null)
        {
            StatusMessage = "Учётная запись недоступна. Войдите снова.";
            RequiresPasswordChange = false;
            _pendingUser = null;
            return;
        }

        account.Password = NewPassword;
        account.MustChangePassword = false;
        await db.SaveChangesAsync();

        var user = _pendingUser;
        _pendingUser = null;
        RequiresPasswordChange = false;
        NewPassword = ConfirmPassword = string.Empty;
        LoginSucceeded?.Invoke(user);
    }
}
