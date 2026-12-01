# Istruzioni per lo sviluppo di RistoManager

## Prima di intervenire

- Leggi `README.md` e i documenti in `docs/`, in particolare `PROJECT_STATUS.md`.
- Controlla branch, modifiche locali e cronologia prima di modificare file. Preserva sempre le modifiche dell'utente; non fare commit o push senza una richiesta esplicita.
- Mantieni C#, .NET 10, WPF, MVVM, CommunityToolkit.Mvvm, EF Core e SQLite. Motiva e documenta ogni proposta di sostituzione prima di applicarla.
- Distingui in documentazione e report ciò che è pianificato, scritto e verificato. Non dichiarare completata una fase sulla sola base della presenza di un progetto o pacchetto.

## Architettura e dipendenze

Direzioni consentite:

- `Application` → `Core`
- `Infrastructure` → `Application` + `Core`
- `AI` → `Application` + `Core`
- `Documents` → `Application` + `Core`
- `UI` → `Application` + `Infrastructure` + `AI` + `Documents`
- `UnitTests` → `Application` + `Core`
- `IntegrationTests` → `Infrastructure` + `Application` + `Core`

`Core` non deve dipendere da WPF, EF Core, SQLite, Serilog, Ollama o implementazioni di filesystem. Le View e i ViewModel passano per casi d'uso e servizi applicativi, mai direttamente per il database. La registrazione delle dipendenze e l'avvio dell'host appartengono alla composition root WPF.

Mantieni le astrazioni essenziali e motivate. Non aggiungere repository, factory, mediator o framework senza una necessità concreta verificabile.

## Regole di dominio e dati

- Esegui in C# tutti i calcoli economici con `decimal`; specifica scala, precisione e regole di arrotondamento per ogni calcolo e persistenza.
- Le conversioni automatiche sono ammesse solo nella stessa famiglia di unità. Massa e volume richiedono una densità specifica dell'ingrediente.
- Ogni acquisto e ogni riga `PurchaseItem` vanno conservati, anche se il prezzo è uguale a quello precedente. `PurchaseItem` è la fonte primaria dello storico: non introdurre una tabella ridondante `IngredientPriceHistory` senza una necessità tecnica documentata.
- I costi storici usano il prezzo disponibile più recente alla data richiesta; mai prezzi futuri. Se manca un acquisto valido, il costo è non determinabile.
- Mantieni distinti fatture e acquisti. Evita doppio conteggio tra acquisti, fatture e spese.
- Conserva riferimenti storici e versioni delle ricette quando necessari per riprodurre analisi passate.
- L'AI è facoltativa e isolata. Non darle accesso incontrollato al database o facoltà di modificare dati. Gestisci timeout, cancellazione ed errori senza bloccare il thread UI.

## SQLite, migrations e backup

- Usa EF Core e migrations; non mescolare `EnsureCreated` con migrations.
- Il percorso previsto del database è `C:\ProgramData\RistoManager\Data\ristomanager.db`, mai la cartella sorgente, `bin`, `obj` o `Program Files`.
- La policy approvata per l'accesso condiviso è il gruppo Windows locale `RistoManagerDataUsers`. L'installer dovrà usare `scripts/Set-RistoManagerDataAccess.ps1` da processo elevato, passare gli account autorizzati e assegnare `Modify` soltanto a `Data` e `Logs`; non concedere scrittura al gruppo integrato `Users`. L'applicazione non deve elevare i privilegi né cambiare ACL a ogni avvio.
- Non mantenere un `DbContext` globale per tutta la vita dell'app WPF: usa unità di lavoro brevi, con scope e transazioni chiari.
- Configura foreign keys, WAL, busy timeout, indici, vincoli e durabilità esplicitamente. Le impostazioni effettive devono essere provate e documentate.
- Prima che il database contenga dati reali, implementa backup e ripristino verificati. In modalità WAL non copiare il solo file principale ignorando WAL/SHM; usa un metodo SQLite coerente, verifica l'integrità e conserva più copie.
- I test di persistenza usano database temporanei isolati. Non puntare mai i test al database dell'utente o a dati reali.

## Qualità e verifiche

- I test devono contenere asserzioni su comportamento osservabile; un test vuoto non prova una funzione.
- Esegui le verifiche pertinenti alla modifica, ad esempio `dotnet build RistoManager.slnx` e `dotnet test RistoManager.slnx`, quando l'ambiente lo consente. Riporta comandi, risultati e limiti senza occultare errori.
- Non aggiungere dati dimostrativi o indicatori inventati presentandoli come reali.
- Gestisci input non validi e guasti con messaggi comprensibili, log utili e stati UI non bloccanti.
- Mantieni `README.md`, `docs/ROADMAP.md` e `docs/PROJECT_STATUS.md` coerenti con lo stato realmente verificato al termine di ogni fase.
- Non implementare una fase successiva mentre l'utente ha chiesto di fermarsi in attesa di approvazione.
