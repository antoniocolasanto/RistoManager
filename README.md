# RistoManager

Gestionale desktop Windows offline-first per ristoranti. L'obiettivo è aiutare il ristoratore a registrare acquisti e spese, controllare l'andamento dei prezzi degli ingredienti e valutare costi e redditività di ricette e piatti.

## Stato attuale

La Fase 1 è consolidata nel branch `main`. La Fase 2 ha aggiunto e verificato l'infrastruttura EF Core/SQLite, l'inizializzazione idempotente, la factory di contesti brevi e una migration di baseline. Il database locale è stato inizializzato nel percorso previsto; il modello applicativo è intenzionalmente privo di entità e tabelle gestionali. Non sono disponibili funzioni CRUD e il prodotto non è pronto per dati reali o distribuzione commerciale.

Lo stato verificato e i limiti dell'audit sono descritti in [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md). Requisiti, architettura e criteri delle fasi sono in `docs/`.

## Tecnologie previste

- C# e .NET 10, WPF e MVVM con CommunityToolkit.Mvvm.
- Microsoft.Extensions.Hosting e Dependency Injection.
- Entity Framework Core con SQLite per la persistenza locale.
- Serilog per i log locali.
- xUnit per test unitari e d'integrazione.
- Ollama locale e facoltativo per le funzioni AI future.

Le scelte principali sono mantenere il funzionamento gestionale offline, conservare i dati sul computer del ristorante e usare calcoli economici deterministici in C#. L'AI non deve scrivere nel database né sostituire i calcoli.

## Struttura del repository

```text
src/
  RistoManager.Core/             Dominio e regole indipendenti dalla UI
  RistoManager.Application/      Casi d'uso e contratti applicativi
  RistoManager.Infrastructure/   Persistenza e servizi tecnici
  RistoManager.UI/               WPF, MVVM e composition root
  RistoManager.AI/               Integrazione AI locale opzionale
  RistoManager.Documents/        Documenti, PDF, immagini e OCR locale
tests/
  RistoManager.UnitTests/
  RistoManager.IntegrationTests/
docs/
  REQUIREMENTS.md
  ARCHITECTURE.md
  ROADMAP.md
  PROJECT_STATUS.md
```

## Configurazione, compilazione e avvio

Per lavorare sul progetto serve Windows e il .NET 10 SDK con il targeting pack WPF. Da PowerShell, nella cartella del repository:

```powershell
dotnet tool restore
dotnet restore RistoManager.slnx --ignore-failed-sources --disable-parallel --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false
dotnet build RistoManager.slnx --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
dotnet test RistoManager.slnx --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
dotnet tool run dotnet-ef migrations list --project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --startup-project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj
dotnet tool run dotnet-ef migrations has-pending-model-changes --project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --startup-project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj
dotnet run --project src/RistoManager.UI/RistoManager.UI.csproj --no-build
```

Questi sono i comandi verificati in questa checkout. Le opzioni seriali hanno evitato il blocco di MSBuild sui build annidati in questo ambiente; il testhost richiede accesso alla comunicazione locale. `dotnet-ef` è fissato nel manifest locale alla versione 10.0.12. Per creare future migrations usa il progetto Infrastructure; la factory di design-time punta a una cartella temporanea e non al database del ristorante.

## Dati e log

Il database si trova in `C:\ProgramData\RistoManager\Data\ristomanager.db`; i log giornalieri sono in `C:\ProgramData\RistoManager\Logs`. All'avvio vengono applicate le migrations EF Core. Al momento la baseline crea solo i metadati di versionamento EF Core, senza entità o tabelle gestionali. L'inizializzazione usa WAL, foreign keys abilitate, busy timeout di 5 secondi e `synchronous=FULL`.

Non usare il progetto con dati reali. La policy ACL approvata prevede il gruppo Windows locale `RistoManagerDataUsers`, con `Modify` solo su `Data` e `Logs`; `scripts/Set-RistoManagerDataAccess.ps1` prepara il provisioning e supporta `-WhatIf`, ma l'esecuzione reale dall'installer e la verifica con un account non amministratore non sono ancora state fatte. Restano inoltre da realizzare il modello gestionale e le relative operazioni; il backup e il ripristino della Fase 3 sono obbligatori prima di conservare dati reali.

## Documenti di progetto

- [Requisiti](docs/REQUIREMENTS.md)
- [Architettura e decisioni](docs/ARCHITECTURE.md)
- [Roadmap e criteri di completamento](docs/ROADMAP.md)
- [Stato verificato e prossimi passi](docs/PROJECT_STATUS.md)
- [Istruzioni permanenti per lo sviluppo](AGENTS.md)
