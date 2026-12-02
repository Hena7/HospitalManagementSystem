using System.Diagnostics;
using HospitalManagementSystem.Data;
using HospitalManagementSystem.Tests;
using HospitalManagementSystem.Web;

namespace HospitalManagementSystem;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (Array.Exists(args, a => a.Equals("--test", StringComparison.OrdinalIgnoreCase)))
        {
            return await HospitalSystemTests.RunAllAsync();
        }

        int port = 5080;
        bool openBrowser = !Array.Exists(args, a => a.Equals("--no-browser", StringComparison.OrdinalIgnoreCase));
        string? customDb = null;

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--port" && int.TryParse(args[i + 1], out int parsedPort))
            {
                port = parsedPort;
            }
            else if (args[i] == "--db")
            {
                customDb = args[i + 1];
            }
        }

        var repository = new HospitalRepository(customDb);
        using var server = new HospitalWebServer(repository);
        string url = server.Start(port);

        Console.WriteLine("=================================================================");
        Console.WriteLine("   Oakridge General Hospital — Hospital Management System (HMS)");
        Console.WriteLine("   Educational Prototype • Fictional Sample Data Only");
        Console.WriteLine("=================================================================");
        Console.WriteLine($"Web Application : {url}");
        Console.WriteLine($"SQLite Database : {repository.DatabasePath}");
        Console.WriteLine("Demo Staff Login: admin / Admin@123  (or reception / Staff@123)");
        Console.WriteLine("Press Ctrl+C or Enter to stop the server.");

        if (openBrowser)
        {
            TryOpenBrowser(url);
        }

        var exitSignal = new TaskCompletionSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            exitSignal.TrySetResult();
        };

        if (!Console.IsInputRedirected)
        {
            _ = Task.Run(() =>
            {
                Console.ReadLine();
                exitSignal.TrySetResult();
            });
        }

        await exitSignal.Task;
        server.Stop();
        return 0;
    }

    private static void TryOpenBrowser(string url)
    {
        try
        {
            string opener = OperatingSystem.IsWindows()
                ? url
                : OperatingSystem.IsMacOS()
                    ? "open"
                    : "xdg-open";

            var psi = OperatingSystem.IsWindows()
                ? new ProcessStartInfo { FileName = url, UseShellExecute = true }
                : new ProcessStartInfo { FileName = opener, ArgumentList = { url }, UseShellExecute = false };

            Process.Start(psi);
        }
        catch
        {
            // Browser launch is best-effort only.
        }
    }
}
