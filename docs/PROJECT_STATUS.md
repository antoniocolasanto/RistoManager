# Stato del progetto

## Verifica

- **Data:** 27 novembre 2026 (Europe/Warsaw).
- **Repository locale:** remote origin configurato su https://github.com/antoniocolasanto/RistoManager.
- **Snapshot verificato:** branch `main`, basato sul commit d2c0b65 (Set up RistoManager phase 1 foundation), preceduto da 6b96e7e (Initial RistoManager solution). Le verifiche sono state ripetute prima del commit di consolidamento della Fase 1.
- **Consolidamento:** il commit di questa revisione raccoglie le modifiche applicative e documentali della Fase 1; l'esito della pubblicazione su `origin/main` è riportato nel resoconto della revisione.
- **SDK:** .NET SDK 10.0.404; runtime .NET 10 e Windows Desktop 10 disponibili; non è presente global.json.

## Fase raggiunta

La **Fase 1 è completata e verificata**: restore, build di tutti gli otto progetti, 11 test e avvio della finestra WPF sono riusciti. Il log giornaliero è stato scritto nel percorso condiviso previsto C:\ProgramData\RistoManager\Logs.

La solution mantiene la struttura a sei progetti applicativi e due progetti di test. Core non ha dipendenze da DI o da implementazioni tecniche; la UI è la composition root. Le funzioni gestionali e il database restano fuori dalla Fase 1.

## Modifiche applicative della Fase 1

- L'avvio dell'host e la costruzione delle dipendenze avvengono nel percorso protetto di startup. Il file appsettings.json carica nome applicazione e timeout di chiusura; AppRuntimeSettings valida entrambi.
- I moduli Application, Infrastructure, AI e Documents sono registrati dalla UI. I moduli AI e documenti sono ancora predisposizioni vuote e non abilitano funzionalità.
- MainViewModel riceve ILogger<MainViewModel> tramite DI anziché usare il logger statico.
- Il logger prova prima C:\ProgramData\RistoManager\Logs, poi le cartelle utente e temporanea se il percorso condiviso non è scrivibile. La gestione del log non impedisce l'avvio; l'errore fatale mostra se esiste un percorso log disponibile.
- Una eccezione non gestita sul thread UI viene registrata, mostrata e provoca la chiusura dell'applicazione; le eccezioni di processo e task vengono registrate. La chiusura dell'host è limitata dal timeout configurato e garantisce il flush del log.
- AppDataPaths centralizza le cartelle previste per database e log e crea ciascuna directory solo quando richiesto. Nessun database viene creato.
- Rimosso da Core il riferimento a Microsoft.Extensions.DependencyInjection.Abstractions e il metodo DI vuoto, mantenendo il dominio indipendente dal container.
- Sostituiti i due test vuoti con test di validazione della configurazione runtime e dei percorsi/creazione di directory temporanee.

## Funzionalità non implementate

- Entità di dominio, casi d'uso, DTO e servizi gestionali.
- DbContext, database, configurazione EF Core/SQLite e migrations.
- Backup/ripristino, ingredienti, fornitori, acquisti, PurchaseItem e storico prezzi.
- Unità di misura, ricette, versioni ricetta, nutrizione e food cost.
- Menu, simulazioni, fatture, import PDF/immagini e OCR.
- Spese, dashboard, report, integrazione Ollama e funzioni AI.
- Installer, pubblicazione self-contained, aggiornamenti e disinstallazione.

Il prodotto non è pronto per dati reali o distribuzione. In particolare la Fase 3 (backup e ripristino compatibili con WAL) deve essere completata prima di usare il database con dati del ristorante.

## Dipendenze NuGet verificate

Riferimenti diretti aggiornati:

- UI: CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.Hosting 10.0.12, Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0.
- Infrastructure: Microsoft.EntityFrameworkCore.Sqlite 10.0.12, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.12.
- Application, AI e Documents: Microsoft.Extensions.DependencyInjection.Abstractions 10.0.12.
- Core: nessun riferimento NuGet diretto.
- UnitTests e IntegrationTests: Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3, xunit.runner.visualstudio 3.1.4, coverlet.collector 6.0.4.

I riferimenti Microsoft.Extensions diretti sono allineati alla versione 10.0.12 dove necessari. Non sono stati aggiunti pacchetti. Non ci sono versioni centralizzate, lock NuGet o audit licenze documentati.

## Verifiche eseguite

Nell'ambiente di questa sessione la compilazione seriale evita un errore silenzioso di MSBuild durante build annidati concorrenti. Per il testhost è necessario poter aprire la comunicazione locale; l'esecuzione in ambiente ristretto restava in attesa prima di avviare i test.

Restore riuscito:

    dotnet restore RistoManager.slnx --ignore-failed-sources --verbosity minimal --disable-parallel --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false

Build riuscita di tutti i progetti, **0 errori, 0 avvisi**:

    dotnet build RistoManager.slnx --verbosity minimal --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false

Test riusciti, **11 superati, 0 falliti**: 6 test d'integrazione sui percorsi e sulle cartelle temporanee; 5 unit test sulle impostazioni runtime.

    dotnet test RistoManager.slnx --no-build --no-restore --verbosity minimal --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false

La UI compilata è stata avviata su Windows. La finestra RistoManager ha mostrato il messaggio iniziale e lo stato di avvio; l'app è stata chiusa dopo la verifica. Il file di log giornaliero è stato creato nel percorso ProgramData. Non sono stati creati o modificati dati gestionali.

## Limiti e problemi residui

1. Non esistono ancora database, migrations o backup: nessun dato reale va inserito.
2. I test coprono impostazioni runtime e percorsi, non eccezioni UI, ACL Windows, fallback del logger o lifecycle dell'host in fault injection.
3. I moduli AI e Documents e i servizi applicativi/infrastrutturali sono ancora vuoti.
4. Il prodotto non ha schermate o funzioni gestionali oltre alla finestra iniziale.
5. Il logger usa il sink file Serilog configurato nel codice; il collegamento di ulteriori opzioni di logging resta da decidere quando serve una configurazione utente.
6. Le verifiche di build/test in questa sessione hanno usato opzioni seriali e accesso del testhost al canale locale. Gli output sono riusciti; i comandi senza tali opzioni avevano fallito o si erano bloccati nell'ambiente ristretto.

## Prossima fase consigliata

Procedere con la **Fase 2 — Database, modello dati, SQLite, EF Core e migrations**. Piano:

1. Definire ingredienti, fornitori, acquisti e righe acquisto iniziali, includendo vincoli e snapshot storici senza introdurre una tabella prezzo duplicata.
2. Scegliere la scala esatta di memorizzazione per importi/prezzi/quantità e le regole di arrotondamento.
3. Definire WAL, synchronous, busy timeout, indici, foreign keys e durata del DbContext.
4. Implementare il DbContext in Infrastructure e la prima migration versionata.
5. Aggiungere test d'integrazione su SQLite temporaneo per schema, vincoli e transazioni.
6. Completare poi la Fase 3 (backup, verifica e restore compatibili con WAL) prima di conservare dati reali.

Le decisioni aperte su rappresentazione monetaria, durabilità e retention dei backup sono dettagliate in ARCHITECTURE.md. Non sono state prese decisioni che cambiano i requisiti o lo stack.
