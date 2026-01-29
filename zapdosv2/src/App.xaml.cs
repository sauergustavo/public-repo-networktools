using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Zapdos.Config;

namespace Zapdos
{
    public partial class App : Application
    {
        public App()
        {
            // Captura exceções que matariam o app silenciosamente
            AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
                Log("AppDomain.UnhandledException", ex.ExceptionObject);

            DispatcherUnhandledException += (_, ex) =>
            {
                Log("Application.DispatcherUnhandledException", ex.Exception);
                ex.Handled = true;
                Shutdown(-1);
            };

            TaskScheduler.UnobservedTaskException += (_, ex) =>
            {
                Log("TaskScheduler.UnobservedTaskException", ex.Exception);
                ex.SetObserved();
            };

            // Hook shutdown event to flush logs
            Exit += OnApplicationExit;

            // Se estiver crashando ainda mais cedo, isso prova que o App foi instanciado
            Log("App.ctor", "App constructor reached");
        }

        private void OnApplicationExit(object sender, ExitEventArgs e)
        {
            // Flush and stop FileLogger background thread
            FileLogger.Shutdown();
        }

        private static void Log(string tag, object ex)
        {
            try
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Zapdos", "logs");

                Directory.CreateDirectory(dir);

                File.AppendAllText(Path.Combine(dir, "startup.log"),
                    $"[{DateTime.Now:O}] {tag}\n{ex}\n\n");
            }
            catch { }
        }
    }
}
