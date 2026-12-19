using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("notch UnseenN7")]
[assembly: AssemblyProduct("notch UnseenN7")]
[assembly: AssemblyVersion("2.4.0.0")]

namespace NotchX
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                LogError("UnhandledException", e.ExceptionObject);
            };
            bool first;
            using (var instance = new Mutex(true, @"Local\NotchX.Desktop.v2", out first))
            {
                if (!first) return;
                try
                {
                    var app = new Application();
                    app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                    {
                        LogError("DispatcherUnhandledException", e.Exception);
                        e.Handled = true;
                    };
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Notch.xaml"))
                    {
                        var window = (Window)XamlReader.Load(stream);
                        using (var controller = new NotchController(window))
                        {
                            app.Run(window);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogError("StartupException", ex);
                }
            }
        }

        private static void LogError(string kind, object ex)
        {
            try
            {
                string path = Path.Combine(StorageManager.BaseDir, "error.log");
                File.AppendAllText(path, DateTime.Now.ToString("s") + " [" + kind + "]\r\n" + ex + "\r\n\r\n");
            }
            catch (Exception) { }
        }
    }
}
