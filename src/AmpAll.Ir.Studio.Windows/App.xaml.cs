using System.Windows;
using AmpAll.Ir.Dsp;

namespace AmpAll.Ir.Studio.Windows;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var options = IrStudioLaunchOptions.Parse(e.Args);
            var window = new MainWindow(options.PresetFilePath);
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "AmpAll IR Studio — argumento de inicialização inválido",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(2);
        }
    }
}
