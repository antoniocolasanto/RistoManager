# Stato del progetto

## Verifica

- **Data:** 1 dicembre 2026 (Europe/Warsaw).
- **Repository:** branch `main`, base consolidata Fase 1 `b8492ad` (`Complete and consolidate phase 1 application foundation`). Nessun commit o push è stato effettuato per la Fase 2.
- **Working tree:** contiene le modifiche della Fase 2 e della documentazione; nessun dato reale o file di database dei test è versionato.
- **SDK:** .NET SDK 10.0.404; runtime .NET 10 e Windows Desktop 10 disponibili.
- **Strumenti EF:** pacchetto Design e tool locale `dotnet-ef` 10.0.12.

## Fase raggiunta

La **Fase 1 è completata e consolidata**. La fondazione della **Fase 2 è implementata e verificata**: build della solution, 19 test, migration di baseline, configurazione SQLite e avvio WPF sono riusciti. La policy ACL è stata approvata: il futuro installer assegnerà l'accesso tramite il gruppo locale `RistoManagerDataUsers`, senza concedere scrittura a tutti gli utenti. Il provisioning e la verifica con un account non amministratore restano aperti fino all'implementazione dell'installer; la Fase 2 non è dichiarata chiusa senza riserve.

La Fase 2 non introduce entità gestionali né tabelle dimostrative. `RistoManagerDbContext` ha un modello applicativo vuoto; la migration `20261127201210_PersistenceFoundation` non contiene DDL applicativo e registra la versione tramite la tabella di metadati EF Core. Il file database è stato creato dall'avvio WPF in `C:\ProgramData\RistoManager\Data\ristomanager.db`. Non contiene dati di ristorante. Nessun test apre o modifica questo database: tutti usano file temporanei isolati.

## Fondazione SQLite implementata

- `AppDataPaths` della Fase 1 fornisce il percorso; `SqliteDatabaseOptions` centralizza connection string e busy timeout (5 secondi, configurabile in `appsettings.json`).
- `RistoManagerDbContext` è creato tramite `AddDbContextFactory`. La factory è singleton; i context sono istanze distinte a durata breve, create e disposte per operazione.
- `DatabaseInitializer` crea la directory dati e applica le migrations con `Migrate`, senza `EnsureCreated`. È idempotente e segnala gli errori tramite `DatabaseInitializationException` e log strutturati.
- L'inizializzatore abilita WAL. Ogni connessione EF abilita foreign keys, `PRAGMA busy_timeout` e `synchronous=FULL`.
- L'inizializzazione SQLite è eseguita su un worker perché Microsoft.Data.Sqlite esegue sincronicamente gli API ADO.NET asincroni; la finestra viene mostrata dopo l'inizializzazione.
- EF Core SQLite conserva `decimal` come testo. Per non perdere precisione si usa il mapping provider diretto, senza conversione a `double`. Un comparatore `EF_DECIMAL` invariant-culture e la funzione `ef_compare` corretta coprono il difetto del provider EF Core 10.0.12 rilevato sotto cultura `it-IT`; i test verificano ordinamento, uguaglianza, confronto e round-trip ad alta precisione. Non esistono ancora campi monetari, quindi scala e arrotondamenti di dominio sono da definire prima di introdurre tali campi.
- La migration iniziale e il relativo snapshot sono versionati in Infrastructure. La factory design-time usa una directory temporanea. Il tool locale `dotnet-ef` è fissato alla versione 10.0.12.

## Fase 1 conservata

- Host WPF, configurazione runtime validata, logging Serilog, gestione errori startup/UI/task e chiusura ordinata.
- `AppDataPaths` centralizza i percorsi di dati e log; `Core` rimane libero da EF Core e dipendenze tecniche.
- La UI è la composition root; `MainViewModel` riceve il logger tramite DI.
- I moduli AI e Documents sono punti di estensione vuoti e non abilitano funzionalità.

## Funzionalità ancora non implementate

- Schema e operazioni CRUD per ingredienti, fornitori, acquisti e `PurchaseItem`; vincoli relazionali, indici e query di storico.
- Unità di misura, ricette, versioni ricetta, valori nutrizionali e food cost.
- Backup, rotazione, verifica integrità e ripristino compatibile con WAL (Fase 3).
- Menu, simulazioni, fatture, import PDF/immagini, OCR, spese, dashboard, report e AI.
- Installer, pubblicazione self-contained, aggiornamenti e disinstallazione.

Il prodotto non è pronto per dati reali. La **Fase 3 — Backup e ripristino** deve essere completata prima di conservare dati del ristorante.

## Dipendenze NuGet e tool

- UI: CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.Hosting 10.0.12, Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0.
- Infrastructure: Microsoft.EntityFrameworkCore.Sqlite 10.0.12, Microsoft.EntityFrameworkCore.Design 10.0.12 (`PrivateAssets=all`), Microsoft.Extensions.DependencyInjection.Abstractions 10.0.12.
- Application, AI e Documents: Microsoft.Extensions.DependencyInjection.Abstractions 10.0.12.
- UnitTests e IntegrationTests: Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3, xunit.runner.visualstudio 3.1.4, coverlet.collector 6.0.4.
- `.config/dotnet-tools.json`: `dotnet-ef` 10.0.12.

Design e `dotnet-ef` sono strumenti di sviluppo richiesti per generare e verificare migrations; non sostituiscono il provider runtime. Le versioni EF sono allineate a 10.0.12. Non è stato aggiunto un servizio o backend remoto.

## Verifiche eseguite

Restore completato. Per evitare avvisi del feed di audit vulnerabilità non raggiungibile in questo ambiente, il restore finale ha usato `-p:NuGetAudit=false`; tale proprietà è stata applicata solo al comando, non alla configurazione del repository. Il pacchetto Design e il tool sono stati ripristinati dopo aver abilitato l'accesso al feed NuGet.

Build riuscita di tutti gli otto progetti, **0 errori e 0 avvisi**:

    dotnet build RistoManager.slnx --no-restore --verbosity minimal --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false

Test riusciti, **19 superati, 0 falliti**: 5 unit test e 14 test d'integrazione.

    dotnet test RistoManager.slnx --no-build --no-restore --verbosity minimal --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false

I test d'integrazione usano SQLite reale su database temporanei e verificano inizializzazione/riapertura e riapplicazione migration, foreign keys, WAL, timeout 7 secondi, `synchronous=FULL`, rollback, context distinti, errore filesystem e precisione/comparazione/ordinamento decimal sotto `it-IT`. Il test decimal inserisce anche una stringa non numerica nel database temporaneo e verifica che l'ordinamento resti totale senza eccezioni native.

Verifica migration:

    dotnet tool run dotnet-ef migrations list --project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --startup-project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --no-build
    dotnet tool run dotnet-ef migrations has-pending-model-changes --project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --startup-project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --no-build

La migration `PersistenceFoundation` è stata trovata; il model snapshot è coerente e non ci sono modifiche pendenti.

La UI è stata avviata realmente su Windows: la finestra `RistoManager` ha mostrato il messaggio iniziale e lo stato di avvio. L'inizializzazione ha creato il database nel percorso ProgramData configurato; la finestra è stata chiusa dopo la verifica. La migration non crea entità gestionali. La directory ProgramData ha ACL ereditati; l'esecuzione è stata verificata con l'account corrente, non con un account standard separato. Non è stato creato il gruppo locale né modificato l'ACL del sistema durante questa fase. Il provisioning di `RistoManagerDataUsers` è responsabilità futura dell'installer.

Lo script ACL è stato analizzato dal parser PowerShell e la sua anteprima `-WhatIf` ha elencato gruppo, membro, directory e assegnazioni previste senza creare file o cambiare ACL. In questo ambiente `Get-LocalGroup` termina con `NullReferenceException` quando interroga il database SAM; per la sola anteprima è stato stubbed il risultato di quella lettura. Non sono state eseguite operazioni di gruppo o ACL reali.

## Limiti e verifiche aperte

1. Integrare nell'installer `scripts/Set-RistoManagerDataAccess.ps1`, passare gli account autorizzati e provare inizializzazione e scrittura con un account membro non amministratore. Lo script ha superato parsing e anteprima `-WhatIf`; l'esecuzione reale non è stata fatta perché richiede l'installer elevato e il database SAM di questo ambiente non è interrogabile.
2. La Fase 3 backup/restore non è implementata. WAL crea file `-wal`/`-shm`: non conservare dati reali prima di backup e ripristino verificati.
3. La migration non contiene schema applicativo per scelta di perimetro. Ingredienti, fornitori, acquisti e `PurchaseItem` saranno modellati dopo l'analisi dei relativi requisiti, senza placeholder.
4. Non sono state eseguite prove di carico o di arresto anomalo per `synchronous=FULL` e busy timeout.
5. Non sono ancora implementati error mapping per CRUD, vincoli di dominio, concorrenza applicativa o servizi di persistenza.
6. La scala monetaria e gli arrotondamenti verranno definiti con i campi economici effettivi; il mapping SQLite testato conserva il `decimal` esatto.

## Prossimo passo

La Fase 3 (backup, verifica e ripristino compatibili con WAL) è il prossimo elemento della roadmap, ma **non è stata avviata**. La verifica ACL standard della Fase 2 resta da completare. Non inserire dati reali.
