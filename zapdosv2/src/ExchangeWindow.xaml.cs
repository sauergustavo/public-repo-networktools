using System.Windows;

namespace Zapdos;

/// <summary>
/// Exchange monitoring window.
/// </summary>
public partial class ExchangeWindow : Window
{
    private readonly ExchangeViewModel _viewModel;

    public ExchangeWindow(string configFilePath)
    {
        InitializeComponent();
        _viewModel = new ExchangeViewModel(configFilePath);
        DataContext = _viewModel;

        Closing += OnClosing;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _viewModel.Dispose();
    }
}
