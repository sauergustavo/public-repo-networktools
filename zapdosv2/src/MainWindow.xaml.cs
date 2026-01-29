using System.Windows;
using Zapdos.Config;

namespace Zapdos;

/// <summary>
/// Main window for exchange selection.
/// </summary>
public partial class MainWindow : Window
{
    private string _currentPath = "";

    public MainWindow()
    {
        InitializeComponent();
        LoadExchanges();
    }

    private void LoadExchanges()
    {
        var items = YamlConfigLoader.GetNavigationItems(_currentPath);

        if (items.Count == 0 && string.IsNullOrEmpty(_currentPath))
        {
            ExchangeList.Visibility = Visibility.Collapsed;
            NoExchangesMessage.Visibility = Visibility.Visible;
            BackButton.Visibility = Visibility.Collapsed;
            if (ManualTestButton != null) ManualTestButton.Visibility = Visibility.Visible;
        }
        else
        {
            ExchangeList.ItemsSource = items;
            ExchangeList.Visibility = Visibility.Visible;
            NoExchangesMessage.Visibility = Visibility.Collapsed;

            // Show back button only if not in root
            bool isRoot = string.IsNullOrEmpty(_currentPath);
            BackButton.Visibility = isRoot ? Visibility.Collapsed : Visibility.Visible;

            // Show Manual Test button only in root
            if (ManualTestButton != null)
            {
                ManualTestButton.Visibility = isRoot ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }

    private void ExchangeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button button && button.DataContext is Zapdos.ViewModels.NavigationItem item)
        {
            if (item.Type == Zapdos.ViewModels.NavigationType.Folder)
            {
                // Navigate into folder
                _currentPath = System.IO.Path.Combine(_currentPath, item.Name);
                LoadExchanges();
            }
            else
            {
                // Open Exchange Window
                var exchangeWindow = new ExchangeWindow(item.FullPath);
                exchangeWindow.Owner = this;
                exchangeWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                exchangeWindow.Show();
            }
        }
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentPath)) return;

        _currentPath = System.IO.Path.GetDirectoryName(_currentPath) ?? "";
        LoadExchanges();
    }

    private void ManualExchange_Click(object sender, RoutedEventArgs e)
    {
        // Open Manual Test Exchange explicitly using Virtual Mode
        var exchangeWindow = new ExchangeWindow("MANUAL_MODE");
        exchangeWindow.Owner = this;
        exchangeWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        exchangeWindow.Show();
    }
}
