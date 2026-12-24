using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ClothingRepair.App.ViewModels;
using ClothingRepair.App.Domain;

namespace ClothingRepair.App.Views;

internal static class ViewHelpers
{
    public static void SelectNumericValueOnFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox textBox) textBox.SelectAll();
    }

    public static void FocusNumericValueOnClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox { IsKeyboardFocusWithin: false } textBox)
        {
            e.Handled = true;
            textBox.Focus();
        }
    }

    public static DataGridRow? GetRow(DataGrid grid, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return null;
        return ItemsControl.ContainerFromElement(grid, source) as DataGridRow;
    }

    public static void SetRowContextMenu(DataGridRow row, RoutedEventHandler edit, RoutedEventHandler delete)
    {
        if (row.ContextMenu is not null) return;

        var menu = new ContextMenu();
        var editItem = new MenuItem { Header = "Изменить" };
        editItem.Click += edit;
        var deleteItem = new MenuItem { Header = "Удалить", Tag = "Danger" };
        deleteItem.Click += delete;
        menu.Items.Add(editItem);
        menu.Items.Add(new Separator
        {
            Margin = new Thickness(-30, 2, 0, 2),
            HorizontalAlignment = HorizontalAlignment.Stretch
        });
        menu.Items.Add(deleteItem);
        row.ContextMenu = menu;
    }

    public static T? GetContextRowItem<T>(object sender) where T : class
    {
        if (sender is not MenuItem menuItem ||
            ItemsControl.ItemsControlFromItemContainer(menuItem) is not ContextMenu contextMenu ||
            contextMenu.PlacementTarget is not DataGridRow row)
            return null;

        return row.Item as T;
    }
}

public partial class CatalogView : UserControl
{
    public CatalogView() => InitializeComponent();

    private void NumericField_OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        ViewHelpers.SelectNumericValueOnFocus(sender, e);

    private void NumericField_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        ViewHelpers.FocusNumericValueOnClick(sender, e);

    private void ServicesGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is CatalogViewModel viewModel &&
            ViewHelpers.GetRow(grid, e) is { } row && row.Item is RepairService service)
        {
            row.IsSelected = true;
            viewModel.SelectedService = service;
        }
        else
            e.Handled = true;
    }

    private void ServicesGrid_LoadingRow(object sender, DataGridRowEventArgs e) =>
        ViewHelpers.SetRowContextMenu(e.Row, EditServiceContextMenu_OnClick, DeleteServiceContextMenu_OnClick);

    private void EditServiceContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CatalogViewModel viewModel || ViewHelpers.GetContextRowItem<RepairService>(sender) is not { } service)
            return;
        viewModel.SelectedService = service;
        viewModel.EditCommand.Execute(null);
    }

    private void DeleteServiceContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CatalogViewModel viewModel || ViewHelpers.GetContextRowItem<RepairService>(sender) is not { } service)
            return;

        viewModel.SelectedService = service;
        if (MessageBox.Show($"Удалить услугу «{service.Name}»?", "Удаление услуги",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            viewModel.DeleteCommand.Execute(service);
    }

    private async void ServiceActiveToggle_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.DataContext is not RepairService service ||
            DataContext is not CatalogViewModel viewModel)
            return;

        var isActive = toggle.IsChecked == true;
        var wasActive = !isActive;
        service.IsActive = isActive;
        try
        {
            await viewModel.SaveActiveAsync(service);
        }
        catch (Exception exception)
        {
            service.IsActive = wasActive;
            MessageBox.Show(exception.Message, "Не удалось изменить доступность услуги", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            toggle.IsChecked = service.IsActive;
        }
    }
}

public partial class ClientsView : UserControl
{
    public ClientsView() => InitializeComponent();

    private void ClientsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && e.OriginalSource is TextBlock &&
            ViewHelpers.GetRow(grid, e)?.Item is Client client && DataContext is ClientsViewModel viewModel)
        {
            viewModel.SelectedClient = client;
            viewModel.ViewDetailsCommand.Execute(null);
        }
    }

    private void ClientsGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is ClientsViewModel viewModel &&
            ViewHelpers.GetRow(grid, e) is { } row && row.Item is Client client)
        {
            row.IsSelected = true;
            viewModel.SelectedClient = client;
        }
        else
            e.Handled = true;
    }

    private void ClientsGrid_LoadingRow(object sender, DataGridRowEventArgs e) =>
        ViewHelpers.SetRowContextMenu(e.Row, EditClientContextMenu_OnClick, DeleteClientContextMenu_OnClick);

    private void EditClientContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ClientsViewModel viewModel || ViewHelpers.GetContextRowItem<Client>(sender) is not { } client)
            return;
        viewModel.SelectedClient = client;
        viewModel.EditCommand.Execute(null);
    }

    private void DeleteClientContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ClientsViewModel viewModel || ViewHelpers.GetContextRowItem<Client>(sender) is not { } client)
            return;

        viewModel.SelectedClient = client;
        if (MessageBox.Show($"Удалить клиента «{client.FullName}»?", "Удаление клиента",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            viewModel.DeleteCommand.Execute(client);
    }
}

public partial class DashboardView : UserControl
{
    public DashboardView() => InitializeComponent();
}

public partial class LoginView : UserControl
{
    public LoginView() => InitializeComponent();

    private LoginViewModel? ViewModel => DataContext as LoginViewModel;

    private void NewPassword_OnChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel) viewModel.NewPassword = NewPasswordBox.Password;
    }

    private void ConfirmPassword_OnChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel) viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
    }

    private async void LoginButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            MessageBox.Show("Экран входа не получил ViewModel. Перезапустите приложение.",
                "Ошибка входа", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        viewModel.UserName = UserNameTextBox.Text;
        viewModel.Password = LoginPassword.Password;
        viewModel.StatusMessage = "Кнопка нажата. Проверяю данные…";
        await viewModel.LoginAsync();
        LoginPassword.Clear();
    }

    private void ChangePasswordButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel) return;
        viewModel.NewPassword = NewPasswordBox.Password;
        viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
        viewModel.ChangePasswordCommand.Execute(null);
        NewPasswordBox.Clear();
        ConfirmPasswordBox.Clear();
    }
}

public partial class MasterWorkView : UserControl
{
    public MasterWorkView() => InitializeComponent();
}

public partial class OrdersView : UserControl
{
    public OrdersView() => InitializeComponent();

    private void NumericField_OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        ViewHelpers.SelectNumericValueOnFocus(sender, e);

    private void NumericField_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        ViewHelpers.FocusNumericValueOnClick(sender, e);

    private void OrdersGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is OrdersViewModel viewModel && viewModel.SelectedOrder is not null)
            viewModel.ViewOrderDetailsCommand.Execute(null);
    }

    private void CancelOrderButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not OrdersViewModel viewModel || !viewModel.CanCancelOrder || viewModel.SelectedOrder is not { } order)
            return;

        if (MessageBox.Show($"Отменить заказ №{order.Number}? Это действие нельзя отменить.", "Подтверждение отмены",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            viewModel.CancelOrderCommand.Execute(null);
    }

    private void IssueOrderButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not OrdersViewModel viewModel || !viewModel.CanIssueOrder || viewModel.SelectedOrder is not { } order)
            return;

        if (MessageBox.Show($"Отметить заказ №{order.Number} как выданный?", "Подтверждение выдачи",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            viewModel.IssueOrderCommand.Execute(null);
    }
}

public partial class ShellView : UserControl
{
    public ShellView() => InitializeComponent();
}

public partial class TeamView : UserControl
{
    public TeamView() => InitializeComponent();

    private void MastersGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && e.OriginalSource is TextBlock &&
            ViewHelpers.GetRow(grid, e)?.Item is Master master && DataContext is TeamViewModel viewModel)
        {
            viewModel.SelectedMaster = master;
            viewModel.ViewDetailsCommand.Execute(null);
        }
    }

    private void MastersGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is TeamViewModel viewModel &&
            ViewHelpers.GetRow(grid, e) is { } row && row.Item is Master master)
        {
            row.IsSelected = true;
            viewModel.SelectedMaster = master;
        }
        else
            e.Handled = true;
    }

    private void MastersGrid_LoadingRow(object sender, DataGridRowEventArgs e) =>
        ViewHelpers.SetRowContextMenu(e.Row, EditMasterContextMenu_OnClick, DeleteMasterContextMenu_OnClick);

    private void EditMasterContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TeamViewModel viewModel || ViewHelpers.GetContextRowItem<Master>(sender) is not { } master)
            return;
        viewModel.SelectedMaster = master;
        viewModel.EditCommand.Execute(null);
    }

    private void DeleteMasterContextMenu_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TeamViewModel viewModel || ViewHelpers.GetContextRowItem<Master>(sender) is not { } master)
            return;

        viewModel.SelectedMaster = master;
        if (MessageBox.Show($"Удалить мастера «{master.FullName}»?", "Удаление мастера",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            viewModel.DeleteCommand.Execute(master);
    }

    private async void MasterActiveToggle_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.DataContext is not Master master ||
            DataContext is not TeamViewModel viewModel)
            return;

        var isActive = toggle.IsChecked == true;
        var wasActive = !isActive;
        master.IsActive = isActive;
        try
        {
            await viewModel.SaveActiveAsync(master);
        }
        catch (Exception exception)
        {
            master.IsActive = wasActive;
            MessageBox.Show(exception.Message, "Не удалось изменить доступность мастера", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            toggle.IsChecked = master.IsActive;
        }
    }

    private void NewMasterButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TeamViewModel viewModel)
            viewModel.NewCommand.Execute(null);
        TemporaryMasterPasswordBox.Clear();
    }

    private void CloseMasterEditor_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TeamViewModel viewModel)
            viewModel.CloseEditorCommand.Execute(null);
        TemporaryMasterPasswordBox.Clear();
    }

    private void MasterPassword_OnChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is TeamViewModel viewModel)
            viewModel.TemporaryPassword = TemporaryMasterPasswordBox.Password;
    }

    private async void SaveMasterButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TeamViewModel viewModel)
        {
            MessageBox.Show("Форма мастера не подключена к данным.", "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        viewModel.TemporaryPassword = TemporaryMasterPasswordBox.Password;
        try
        {
            await viewModel.SaveAsync();
            if (string.IsNullOrEmpty(viewModel.FullName)) TemporaryMasterPasswordBox.Clear();
        }
        catch (Exception exception)
        {
            MessageBox.Show(exception.Message, "Не удалось сохранить мастера", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

