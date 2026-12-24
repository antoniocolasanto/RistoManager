using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RistoManager.AI;
using RistoManager.Application;
using RistoManager.Application.Configuration;
using RistoManager.Application.Persistence;
using RistoManager.Documents;
using RistoManager.Infrastructure;
using RistoManager.Infrastructure.Storage;
using RistoManager.UI.ViewModels;
using RistoManager.UI.Views;
using Serilog;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using System.Windows;

namespace RistoManager.UI;

public partial class App : System.Windows.Application
{
    private IHost? _host;
    private AppRuntimeSettings _settings = AppRuntimeSettings.Default;
    private readonly string? _logDirectory;

    public App()
    {
        DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        var bootstrapLogger = CreateBootstrapLogger();
        _logDirectory = bootstrapLogger.LogDirectory;
        Log.Logger = bootstrapLogger.Logger;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _host = CreateHost();
            await _host.StartAsync();
            await _host.Services
                .GetRequiredService<IDatabaseInitializer>()
                .InitializeAsync();

            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();
            mainWindow.Show();

            Log.Information(
                "Avvio di {ApplicationName} completato.",
                _settings.ApplicationName);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Errore fatale durante l'avvio dell'applicazione.");

            var logLocation = _logDirectory is null
                ? "La registrazione su file non è disponibile."
                : $"Log: {_logDirectory}";

            var startupMessage = ex is DatabaseInitializationException failure
                ? $"Errore durante {failure.Stage}. {failure.Guidance}"
                : "Impossibile avviare RistoManager.";
            var technicalDetail = ex is DatabaseInitializationException databaseError
                ? $"\nPercorso: {databaseError.AffectedPath}" +
                    (databaseError.ExtendedCode is int code ? $"\nCodice SQLite esteso: {code}" : "")
                : string.Empty;

            MessageBox.Show(
                $"{startupMessage}{technicalDetail}\n{logLocation}",
                "Errore di avvio",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Log.Information("Chiusura di {ApplicationName} in corso.", _settings.ApplicationName);

            if (_host is not null)
            {
                try
                {
                    _host.StopAsync(_settings.ShutdownTimeout).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Errore durante la chiusura ordinata dell'host.");
                }
                finally
                {
                    _host.Dispose();
                    _host = null;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Errore durante la chiusura dell'applicazione.");
        }
        finally
        {
            Log.CloseAndFlush();
            base.OnExit(e);
        }
    }

    private IHost CreateHost() => Host.CreateDefaultBuilder()
        .UseContentRoot(AppContext.BaseDirectory)
        .ConfigureAppConfiguration(configuration =>
        {
            configuration.SetBasePath(AppContext.BaseDirectory);
            configuration.AddJsonFile(
                "appsettings.json",
                optional: false,
                reloadOnChange: false);
            configuration.AddEnvironmentVariables(prefix: "RistoManager__");
        })
        .UseSerilog()
        .ConfigureServices((context, services) =>
        {
            _settings = ReadSettings(context.Configuration);
            services.AddSingleton(_settings);

            services.AddApplication();
            services.AddInfrastructure(
                ReadDatabaseOptions(context.Configuration),
                ReadDatabaseBackupSettings(context.Configuration));
            services.AddAI();
            services.AddDocuments(Path.Combine(AppContext.BaseDirectory, "RistoManager.UI.exe"));

            services.AddSingleton<MainWindow>();
            services.AddTransient<MainViewModel>();
            services.AddTransient<IngredientsViewModel>();
            services.AddTransient<SuppliersViewModel>();
            services.AddTransient<PurchasesViewModel>();
            services.AddTransient<RecipesViewModel>();
            services.AddTransient<MenuViewModel>();
            services.AddTransient<ReportsViewModel>();
            services.AddTransient<AssistantViewModel>();
            services.AddTransient<ExpensesViewModel>();
            services.AddTransient<InvoicesViewModel>();
            services.AddSingleton<AutomaticDatabaseBackupStatus>();
            services.AddHostedService<AutomaticDatabaseBackupHostedService>();
        })
        .Build();

    private void App_DispatcherUnhandledException(
        object sender,
        System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Fatal(
            e.Exception,
            "Eccezione non gestita sul thread UI. L'applicazione verrà chiusa per proteggere i dati.");

        MessageBox.Show(
            "Si è verificato un errore imprevisto. RistoManager verrà chiuso per proteggere i dati.",
            "Errore imprevisto",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
        Shutdown(-1);
    }

    private void CurrentDomain_UnhandledException(
        object sender,
        UnhandledExceptionEventArgs e)
    {
        Log.Fatal(
            e.ExceptionObject as Exception,
            "Eccezione non gestita nel processo. IsTerminating: {IsTerminating}. Dettaglio: {ExceptionObject}",
            e.IsTerminating,
            e.ExceptionObject);
    }

    private void TaskScheduler_UnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(
            e.Exception,
            "Eccezione non osservata in un Task asincrono.");

        e.SetObserved();
    }

    private static (string? LogDirectory, Serilog.ILogger Logger) CreateBootstrapLogger()
    {
        var commonApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.CommonApplicationData);
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);
        var temporaryDirectory = Path.GetTempPath();

        var isolatedRoot = Environment.GetEnvironmentVariable("RistoManager__Database__RootDirectory");
        var candidates = (!string.IsNullOrWhiteSpace(isolatedRoot) ? new[] { isolatedRoot } : new[]
            {
                commonApplicationData,
                localApplicationData,
                temporaryDirectory
            })
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        Exception? lastError = null;

        foreach (var rootDirectory in candidates)
        {
            try
            {
                var paths = new AppDataPaths(rootDirectory);
                paths.EnsureLogDirectory();

                var logger = new LoggerConfiguration()
                    .MinimumLevel.Information()
                    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
                    .WriteTo.File(
                        Path.Combine(paths.LogDirectory, "log-.txt"),
                        rollingInterval: RollingInterval.Day,
                        fileSizeLimitBytes: 10 * 1024 * 1024,
                        rollOnFileSizeLimit: true,
                        retainedFileCountLimit: 31)
                    .CreateLogger();

                if (string.IsNullOrWhiteSpace(isolatedRoot) && !string.Equals(
                        paths.RootDirectory,
                        commonApplicationData,
                        StringComparison.OrdinalIgnoreCase))
                {
                    logger.Warning(
                        "La cartella log condivisa non è disponibile. I log vengono salvati in {LogDirectory}.",
                        paths.LogDirectory);
                }

                return (paths.LogDirectory, logger);
            }
            catch (Exception ex) when (ex is IOException
                                      or UnauthorizedAccessException
                                      or ArgumentException
                                      or NotSupportedException
                                      or SecurityException)
            {
                lastError = ex;
            }
        }

        var fallbackLogger = new LoggerConfiguration()
            .MinimumLevel.Warning()
            .CreateLogger();

        fallbackLogger.Error(
            lastError,
            "Non è stato possibile aprire una destinazione per i log su file.");

        return (null, fallbackLogger);
    }

    private static AppRuntimeSettings ReadSettings(IConfiguration configuration)
    {
        var applicationName = configuration["Application:Name"]
            ?? AppRuntimeSettings.Default.ApplicationName;
        var shutdownTimeoutValue = configuration["Application:ShutdownTimeoutSeconds"];
        var shutdownTimeoutSeconds = AppRuntimeSettings.Default.ShutdownTimeoutSeconds;

        if (!string.IsNullOrWhiteSpace(shutdownTimeoutValue)
            && !int.TryParse(
                shutdownTimeoutValue,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out shutdownTimeoutSeconds))
        {
            throw new InvalidOperationException(
                "Application:ShutdownTimeoutSeconds deve essere un numero intero.");
        }

        return new AppRuntimeSettings(applicationName, shutdownTimeoutSeconds).Validate();
    }

    private static SqliteDatabaseOptions ReadDatabaseOptions(IConfiguration configuration)
    {
        var busyTimeoutValue = configuration["Database:BusyTimeoutSeconds"];
        var busyTimeoutSeconds = SqliteDatabaseOptions.DefaultBusyTimeoutSeconds;

        if (!string.IsNullOrWhiteSpace(busyTimeoutValue)
            && !int.TryParse(
                busyTimeoutValue,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out busyTimeoutSeconds))
        {
            throw new InvalidOperationException(
                "Database:BusyTimeoutSeconds deve essere un numero intero.");
        }

        var configuredRootDirectory = configuration["Database:RootDirectory"];
        var paths = string.IsNullOrWhiteSpace(configuredRootDirectory)
            ? AppDataPaths.FromCommonApplicationData()
            : new AppDataPaths(configuredRootDirectory);

        return new SqliteDatabaseOptions(
            paths,
            busyTimeoutSeconds).Validate();
    }

    private static DatabaseBackupSettings ReadDatabaseBackupSettings(IConfiguration configuration)
    {
        var automaticEnabledValue = configuration["Backups:AutomaticEnabled"];
        var automaticEnabled = DatabaseBackupSettings.DefaultAutomaticEnabled;
        if (!string.IsNullOrWhiteSpace(automaticEnabledValue)
            && !bool.TryParse(automaticEnabledValue, out automaticEnabled))
        {
            throw new InvalidOperationException("Backups:AutomaticEnabled deve essere true o false.");
        }

        var intervalHours = ReadPositiveIntegerSetting(
            configuration["Backups:AutomaticIntervalHours"],
            DatabaseBackupSettings.DefaultAutomaticIntervalHours,
            "Backups:AutomaticIntervalHours");
        var retentionCount = ReadPositiveIntegerSetting(
            configuration["Backups:RetentionCount"],
            DatabaseBackupSettings.DefaultRetentionCount,
            "Backups:RetentionCount");

        return new DatabaseBackupSettings(automaticEnabled, intervalHours, retentionCount).Validate();
    }

    private static int ReadPositiveIntegerSetting(string? value, int defaultValue, string settingName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
        {
            throw new InvalidOperationException($"{settingName} deve essere un numero intero.");
        }

        return result;
    }
}
