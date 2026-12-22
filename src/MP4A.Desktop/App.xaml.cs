using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;
using Windows.Storage;

namespace Soundroom;

public partial class App : Application
{
    private static readonly IntPtr PerMonitorDpiAwareV2 = new(-4);

    private Window? window;

    [ModuleInitializer]
    internal static void InitializeDpiAwareness() => SetProcessDpiAwarenessContext(PerMonitorDpiAwareV2);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => Diagnostics.Write("Unhandled application exception", args.Exception);
    }

    protected override async void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        AppInstance? instance = null;
        AppActivationArguments? activation = null;
        string[] commandLine = Environment.GetCommandLineArgs()[1..];
        bool restoreRequested = commandLine.FirstOrDefault() == "--restore-library-backup";
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        try
        {
            activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            string profile = Path.TrimEndingDirectorySeparator(Diagnostics.DataDirectory).ToUpperInvariant();
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile)));
            instance = AppInstance.FindOrRegisterForKey("MP4A-" + key);
            if (!instance.IsCurrent && activation is not null)
            {
                if (!restoreRequested)
                {
                    await instance.RedirectActivationToAsync(activation);
                    Exit();
                    return;
                }
            }
            if (instance.IsCurrent)
                instance.Activated += (_, received) => dispatcher.TryEnqueue(() => ActivateFiles(ReadPaths(received)));
        }
        catch (Exception error) { Diagnostics.Write("Redirecting MP4A activation", error); }

        try
        {
            if (restoreRequested)
            {
                if (commandLine.Length != 2)
                    throw new ArgumentException("Usage: MP4A.exe --restore-library-backup <backup-file-name.db>");
                if (instance?.IsCurrent != true)
                    throw new InvalidOperationException("Close MP4A for this profile before restoring a library backup.");
                LibraryRecovery.Restore(Diagnostics.DataDirectory, commandLine[1]);
                Diagnostics.RecordHealth(Diagnostics.HealthEvent.LibraryRestoreCompleted);
            }
            window = new MainWindow();
        }
        catch (Exception error)
        {
            window = new Window
            {
                Title = "MP4A",
                Content = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Margin = new Thickness(24),
                    TextWrapping = TextWrapping.Wrap,
                    Text = Diagnostics.Report("Could not start MP4A", error) + $"\n\nLog location\n{Diagnostics.LogFile}"
                }
            };
        }
        window.Activate();
        if (restoreRequested)
            return;
        var paths = ReadPaths(activation);
        if (paths.Length == 0)
            paths = Environment.GetCommandLineArgs()[1..];
        ActivateFiles(paths);
    }

    private void ActivateFiles(string[] paths)
    {
        if (window is MainWindow main)
        {
            main.Activate();
            main.OpenActivatedFiles(paths);
        }
    }

    private static string[] ReadPaths(AppActivationArguments? activation)
    {
        if (activation?.Data is IFileActivatedEventArgs files)
            return files.Files.OfType<StorageFile>().Select(file => file.Path).ToArray();
        if (activation?.Data is not ILaunchActivatedEventArgs launch || string.IsNullOrWhiteSpace(launch.Arguments))
            return [];
        IntPtr arguments = CommandLineToArgvW("MP4A " + launch.Arguments, out int count);
        if (arguments == IntPtr.Zero)
            return [];
        try
        {
            return Enumerable.Range(1, count - 1)
                .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(arguments, i * IntPtr.Size)) ?? "").ToArray();
        }
        finally { LocalFree(arguments); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr allocation);
}
