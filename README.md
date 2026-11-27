# RistoManager

Gestionale desktop Windows offline-first per ristoranti. L'obiettivo è aiutare il ristoratore a registrare acquisti e spese, controllare l'andamento dei prezzi degli ingredienti e valutare costi e redditività di ricette e piatti.

## Stato attuale

La Fase 1 delle fondamenta applicative è stata completata e verificata nel working tree: la solution compila, i test di configurazione e percorsi passano e la finestra WPF si avvia. Il progetto resta una base tecnica: non contiene ancora le funzioni gestionali, un modello dati, un `DbContext` o migrations. Non è pronto per gestire dati reali né per la distribuzione commerciale.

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
dotnet restore RistoManager.slnx --ignore-failed-sources --disable-parallel --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false
dotnet build RistoManager.slnx --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
dotnet test RistoManager.slnx --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
dotnet run --project src/RistoManager.UI/RistoManager.UI.csproj --no-build
```

Questi sono i comandi verificati in questa checkout. Le opzioni seriali hanno evitato il blocco di MSBuild sui build annidati in questo ambiente; il testhost richiede accesso alla comunicazione locale. I risultati sono registrati in `docs/PROJECT_STATUS.md`.

## Dati e log

Il percorso previsto per il futuro database è `C:\ProgramData\RistoManager\Data\ristomanager.db`. La creazione e la configurazione del database non sono implementate. Il codice attuale tenta di scrivere i log giornalieri in `C:\ProgramData\RistoManager\Logs`; la gestione dei permessi e del caso in cui la cartella non sia scrivibile deve essere consolidata prima della distribuzione.

Non usare il progetto con dati reali. Prima di farlo dovranno essere completate persistenza, migrations, backup verificabili e ripristino controllato.

## Documenti di progetto

- [Requisiti](docs/REQUIREMENTS.md)
- [Architettura e decisioni](docs/ARCHITECTURE.md)
- [Roadmap e criteri di completamento](docs/ROADMAP.md)
- [Stato verificato e prossimi passi](docs/PROJECT_STATUS.md)
- [Istruzioni permanenti per lo sviluppo](AGENTS.md)
