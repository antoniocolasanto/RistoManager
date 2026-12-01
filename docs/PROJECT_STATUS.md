# Stato del progetto

## Verifica

- **Data:** 1 dicembre 2026 (Europe/Warsaw).
- **Repository:** branch `main`, commit di base `a9243a5` (`Complete phase 2 local database foundation`). Nessun commit o push della Fase 3 è stato autorizzato o effettuato.
- **Working tree:** contiene modifiche non committate della Fase 3. Nessun file temporaneo, database di test o dato del ristorante è destinato al repository.
- **SDK:** .NET SDK 10.0.404; runtime .NET 10 e Windows Desktop 10 disponibili.
- **Tool EF:** pacchetto Design e tool locale `dotnet-ef` 10.0.12.

## Stato delle fasi

La Fase 1 è completata e consolidata. La Fase 2 è consolidata nel commit `a9243a5`: EF Core/SQLite, inizializzazione idempotente, factory di contesti brevi e migration baseline vuota. La policy ACL approvata usa il gruppo Windows locale `RistoManagerDataUsers`; il provisioning dall'installer e la prova con un account Windows standard restano aperti.

La Fase 3 implementa backup manuali e automatici, verifica SQLite, rotazione delle copie, destinazione esterna e ripristino controllato con copia di sicurezza. La build e la suite di test sono riuscite; il progetto WPF compila, ma l'avvio runtime non è stato ripetuto in questa sessione perché usa database e log in ProgramData. La Fase 3 non crea entità/tabelle dimostrative e tutti i suoi test usano database temporanei isolati.

Il modello applicativo è ancora vuoto: `RistoManagerDbContext` e la migration `20261127201210_PersistenceFoundation` non contengono tabelle gestionali. Il database ProgramData contiene solo i metadati di migration iniziale; non usare il prodotto con dati reali.

## Fase 3 implementata

- Contratto applicativo `IDatabaseBackupService` e risultati tipizzati per backup e ripristino.
- Copia consistente tramite `Microsoft.Data.Sqlite.SqliteConnection.BackupDatabase`, compatibile con dati confermati ancora nel WAL.
- Directory gestita `C:\ProgramData\RistoManager\Data\Backups`; policy predefinita `Backups:AutomaticEnabled=true`, `AutomaticIntervalHours=24`, `RetentionCount=30`, configurabile in `appsettings.json` (intervallo ammesso 1–168 ore; retention 2–365 copie).
- Backup manuali locali e destinazione `.db` scelta dall'utente; il servizio non sovrascrive una destinazione esistente. La retention riguarda solo le copie gestite, non i supporti esterni.
- File temporaneo nella stessa directory, verifica prima e dopo la copia, consolidamento della copia in un file SQLite con journal `DELETE`, pubblicazione solo dopo esito positivo e rimozione dei file parziali.
- Controlli `PRAGMA integrity_check`, `PRAGMA foreign_key_check`, presenza della cronologia migrations EF e compatibilità di ogni migration applicata.
- Rotazione delle copie gestite; i file manuali su destinazione esterna non vengono rimossi dalla retention.
- Backup preventivo prima di applicare migrations a un database esistente; in caso di errore il database non viene migrato.
- Ripristino dopo selezione e conferma esplicita, validazione prima di sostituire i dati, copia di sicurezza dello stato corrente, applicazione di migrations mancanti e verifica successiva. In caso di errore viene tentato il ripristino della copia di sicurezza.
- Il backup automatico è controllato quando la finestra è caricata e poi ogni ora mentre l'app è aperta. Un errore del backup programmato viene mostrato/loggato senza impedire l'apertura; l'errore del backup obbligatorio per una migration impedisce invece la migration.
- Operazioni SQLite eseguite su worker thread; serializzazione tra backup e restore tramite gate asincrono.

## Verifiche Fase 3

**Stato:** verifiche automatiche completate; avvio WPF runtime non ripetuto in questa sessione.

I test d'integrazione aggiunti usano directory temporanee e SQLite reale. Coprono snapshot di dati WAL non checkpointati, assenza di sidecar WAL nella copia, rotazione, copia su destinazione esterna, backup programmato, esclusione delle copie pre-migration dal controllo di freschezza, restore e copia dello stato precedente, migrations mancanti, rifiuto di file corrotti, backup obbligatorio pre-migration e inizializzazione indipendente dal backup programmato. La suite contiene 5 test unitari e 25 test d'integrazione; tutti i 30 test sono superati.

Comandi finali previsti/eseguiti:

```powershell
dotnet build RistoManager.slnx --no-restore --verbosity minimal --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
dotnet test RistoManager.slnx --no-restore --verbosity minimal --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
```

Risultati:

- `dotnet build RistoManager.slnx ...`: riuscito, tutti gli 8 progetti, 0 avvisi e 0 errori. La compilazione comprende WPF e XAML.
- `dotnet test RistoManager.slnx --no-build --no-restore ...`: riuscito, 25 test d'integrazione + 5 unitari, 0 fallimenti.
- Il primo test avviato senza autorizzazione di comunicazione locale è rimasto fermo all'avvio del testhost; è stato interrotto. Il comando è stato poi ripetuto con il livello di esecuzione richiesto e completato con successo.
- `git diff --check`: nessun errore di whitespace; Git ha segnalato solo la normale conversione LF→CRLF configurata nel working copy.
- Non è stato lanciato il processo WPF in questa sessione: l'avvio apre il database reale e scrive i log in ProgramData. L'ultima prova runtime WPF documentata resta quella della Fase 2. Questa sessione verifica compilazione e risoluzione XAML, non un nuovo avvio visibile.

## Fase 1 e 2 conservate

- Host WPF, MVVM, Dependency Injection, Serilog, configurazione validata, gestione errori e chiusura ordinata.
- `AppDataPaths` centralizza i percorsi; `Core` non dipende da WPF o tecnologie di persistenza.
- `RistoManagerDbContext` viene creato per operazione con `AddDbContextFactory`, senza singleton di contesto.
- `DatabaseInitializer` applica le migrations idempotenti con `Migrate`, attiva WAL e converte gli errori in `DatabaseInitializationException`.
- Connessioni EF usano foreign keys, busy timeout configurabile e `synchronous=FULL`.
- SQLite conserva `decimal` come testo; funzioni e collation invariant-culture coprono comparazioni e ordinamenti senza conversione a `double`. Scala monetaria e arrotondamenti sono ancora da definire prima di introdurre i campi economici.

## Funzioni mancanti e limiti

- Nessuna gestione di ingredienti, fornitori, acquisti, storico prezzi, ricette, unità, food cost o menu.
- Nessuna gestione di fatture/documenti/OCR, spese, dashboard/report o AI.
- Nessun installer, pubblicazione self-contained, aggiornamento o disinstallazione.
- Policy ACL approvata non ancora applicata dall'installer; test con account Windows standard mancante.
- Nessuna prova di recovery dopo terminazione forzata o guasto hardware; da eseguire prima del rilascio. Il ramo di rollback automatico in caso di errore durante il restore non ha ancora un test di guasto dedicato.
- La retention per copie locali gestite non sostituisce la responsabilità dell'utente di conservare copie esterne e verificare periodicamente il supporto.
- L'applicazione resta una shell tecnica; non usarla per dati di ristoranti o come prodotto commerciale.

## Dipendenze NuGet e tool

- UI: CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.Hosting 10.0.12, Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0.
- Infrastructure: Microsoft.EntityFrameworkCore.Sqlite 10.0.12, Microsoft.EntityFrameworkCore.Design 10.0.12 (`PrivateAssets=all`), Microsoft.Extensions.DependencyInjection.Abstractions 10.0.12.
- Application, AI e Documents: Microsoft.Extensions.DependencyInjection.Abstractions 10.0.12.
- UnitTests e IntegrationTests: Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3, xunit.runner.visualstudio 3.1.4, coverlet.collector 6.0.4.
- `.config/dotnet-tools.json`: `dotnet-ef` 10.0.12.

## Prossimo passo

La prossima fase proposta è la Fase 4: analizzare il modello dati e implementare ingredienti, fornitori, acquisti e storico prezzi. Attendere la conferma dell'utente prima di iniziarla. Prima di qualunque uso con dati reali restano comunque necessari il modello gestionale e il provisioning/verifica dei permessi tramite installer.
