using System.Windows;
using ClothingRepair.App.Data;
using ClothingRepair.App.ViewModels;

namespace ClothingRepair.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CommandErrorHub.Error += exception => Dispatcher.Invoke(() =>
            MessageBox.Show(exception.Message, "Не удалось выполнить действие", MessageBoxButton.OK, MessageBoxImage.Warning));
        try
        {
            var factory = new AppDbContextFactory();
            await DatabaseInitializer.InitializeAsync(factory);
            var window = new MainWindow { DataContext = new AppRootViewModel(factory) };
            MainWindow = window;
            window.Show();
        }
        catch (Exception exception)
        {
            MessageBox.Show($"Не удалось подготовить локальную базу данных.\n\n{exception.Message}",
                "Ошибка запуска", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
