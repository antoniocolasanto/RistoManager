#:property PublishAot=false
#:project ../src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RistoManager.Application;
using RistoManager.Application.Management;
using RistoManager.Application.Persistence;
using RistoManager.Core.Domain;
using RistoManager.Core.Units;
using RistoManager.Infrastructure;
using RistoManager.Infrastructure.Storage;
using System.Diagnostics;
using System.Reflection;

// The child receives an opaque directory name, never a configured database path.
if (args is ["--writer", var name] && name.StartsWith("RM-Load-", StringComparison.Ordinal)
    && name == Path.GetFileName(name) && Guid.TryParseExact(name[8..], "N", out _))
{
    var isolated = new AppDataPaths(Path.Combine(Path.GetTempPath(), name));
    using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = isolated.DatabasePath, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
    db.Open();
    using var cmd = db.CreateCommand();
    cmd.CommandText = """
        PRAGMA synchronous=FULL;
        PRAGMA wal_autocheckpoint=0;
        CREATE TABLE CrashProbe (Id INTEGER PRIMARY KEY);
        INSERT INTO CrashProbe VALUES(1);
        BEGIN IMMEDIATE;
        INSERT INTO CrashProbe VALUES(2);
        """;
    cmd.ExecuteNonQuery();
    Console.WriteLine("transaction-open");
    await Task.Delay(TimeSpan.FromSeconds(30));
    return;
}
if (args.Length != 0) throw new ArgumentException("No external paths allowed.");

var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"RM-Load-{Guid.NewGuid():N}"));
var options = new SqliteDatabaseOptions(new AppDataPaths(root.FullName), 10);
try
{
    using var provider = new ServiceCollection().AddLogging().AddApplication().AddInfrastructure(options).BuildServiceProvider();
    var init = provider.GetRequiredService<IDatabaseInitializer>();
    await init.InitializeAsync();
    var inventory = provider.GetRequiredService<InventoryManagementService>();
    var reports = provider.GetRequiredService<ReportService>();
    var supplier = await inventory.SaveSupplierAsync(new(null, "Fornitore test", null, null, null, null, null));
    var lines = new List<PurchaseLineDraft>();
    for (int i = 0; i < 20; ++i)
    {
        var ingredient = await inventory.SaveIngredientAsync(new(null, $"Prodotto {i}", "Test", null,
            MeasurementUnit.Gram, null, null, null, null, null, null));
        lines.Add(new(ingredient.Id, ingredient.Name, MeasurementUnit.Gram, 1, 1000, MeasurementUnit.Gram, 2.50m));
    }
    var end = new DateOnly(2026, 12, 1);
    var start = end.AddDays(-29);
    using (var db = provider.GetRequiredService<IDbContextFactory<RistoManagerDbContext>>().CreateDbContext())
    {
        for (int i = 0; i < 1000; i++)
        {
            db.Purchases.Add(Purchase.Create(supplier.Id, end.AddDays(-i), null, null, lines));
            if (i % 50 == 49)
            {
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }
        }
    }

    await Measure("Report 30 giorni", async () =>
    {
        var report = await reports.LoadAsync(start, end);
        Require(report.PurchaseCount == 30 && report.PurchaseTotal == 1500 && report.ComparableCount == 20);
    });
    await Measure("Storico 20000 righe", async () => Require((await inventory.GetPurchaseHistoryAsync()).Count == 20000));
    var prices = provider.GetRequiredService<IRecipeDataStore>();
    var ids = lines.Select(line => line.IngredientId).ToArray();
    await Measure("Prezzi ricetta 20 ingredienti", async () =>
    {
        var values = await prices.GetLatestPurchasePricesAsOfAsync(ids, end);
        Require(values.Count == 20 && values.Values.All(price => price == 0.0025m));
    });
    var backups = provider.GetRequiredService<IDatabaseBackupService>();
    var backup = await backups.CreateManualBackupAsync();
    var expenses = provider.GetRequiredService<ExpenseService>();
    await Task.WhenAll(Enumerable.Range(0, 4).Select(async worker =>
    {
        for (int i = 0; i < 25; i++)
            await expenses.SaveAsync(new(end, "Prova", $"Operatore {worker} / {i}", 1));
    }).Append(Task.Run(async () =>
    {
        for (int i = 0; i < 8; i++)
        {
            var snapshot = await reports.LoadAsync(start, end);
            Require(snapshot.PurchaseTotal == 1500 && snapshot.ExpenseTotal == snapshot.Expenses.Count);
        }
    })));
    Require((await reports.LoadAsync(start, end)).ExpenseTotal == 100);
    options.ClearPool();

    var executable = Environment.ProcessPath!;
    var launch = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
    if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        launch.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    launch.ArgumentList.Add("--writer");
    launch.ArgumentList.Add(root.Name);
    using (var child = Process.Start(launch)!)
    {
        try { Require(await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)) == "transaction-open"); }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
    }
    await init.InitializeAsync();
    using (var connection = new SqliteConnection(options.ConnectionString))
    {
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check";
        Require((string?)command.ExecuteScalar() == "ok");
        command.CommandText = "SELECT group_concat(Id) FROM CrashProbe";
        Require((string?)command.ExecuteScalar() == "1");
    }
    Require((await reports.LoadAsync(start, end)).Total == 1600);
    await backups.RestoreBackupAsync(backup.FilePath);
    Require((await reports.LoadAsync(start, end)).Total == 1500);
    Console.WriteLine("OK 100 scritture, letture concorrenti, arresto forzato, WAL, integrità e ripristino");
}
finally
{
    options.ClearPool();
    root.Delete(recursive: true);
}

static void Require(bool condition)
{
    if (!condition) throw new InvalidOperationException("Verifica fallita.");
}

static async Task Measure(string label, Func<Task> action)
{
    await action();
    var times = new List<double>();
    var before = GC.GetTotalAllocatedBytes(true);
    for (int i = 0; i < 5; i++)
    {
        var timer = Stopwatch.StartNew();
        await action();
        times.Add(timer.Elapsed.TotalMilliseconds);
    }
    var allocated = (GC.GetTotalAllocatedBytes(true) - before) / 5;
    Console.WriteLine($"{label}: mediana {times.Order().ElementAt(2):F1} ms, allocati {allocated:N0} byte medi");
}
