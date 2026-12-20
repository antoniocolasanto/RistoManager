# Architettura e decisioni tecniche

## Stato

Le Fasi 1–6 sono consolidate. La solution mantiene .NET 10, WPF, MVVM, CommunityToolkit.Mvvm, EF Core e SQLite. Build e 52 test sono superati; lo stato dell'avvio WPF aggiornato è riportato in `PROJECT_STATUS.md`.

## Confini e dipendenze

```text
WPF/UI (composition root)
  ├── Application ──> Core
  ├── Infrastructure ──> Application + Core
  ├── AI ──> Application + Core
  └── Documents ──> Application + Core

UnitTests ──> Application + Core
IntegrationTests ──> Infrastructure + Application + Core
```

- **Core:** entità, value object, regole, conversioni unità, precisione e calcoli puri. Nessun riferimento a WPF, EF Core, SQLite, Serilog, Ollama o filesystem concreto.
- **Application:** casi d'uso, DTO e contratti. `InventoryManagementService` orchestra ingredienti, fornitori, acquisti e storico; `RecipeManagementService` crea versioni e coordina il calcolo as-of con il recupero dei prezzi.
- **Infrastructure:** `RistoManagerDbContext`, configurazioni EF, migrations, servizi SQLite e backup.
- **UI:** host WPF, DI, ViewModel e viste. I ViewModel usano servizi Application; nessuna vista accede al `DbContext`.
- **AI** e **Documents:** moduli isolati, ancora senza le funzioni gestionali delle fasi 7 e 9.

Non sono stati introdotti repository generici, mediator o ORM alternativi. `IDbContextFactory<RistoManagerDbContext>` crea un contesto breve per ogni operazione; ogni datastore smaltisce il proprio contesto. Un contesto EF non è mantenuto per la vita della finestra.

## Persistenza e schema

`AppDataPaths` centralizza il database predefinito in `C:\ProgramData\RistoManager\Data\ristomanager.db`, i log in `C:\ProgramData\RistoManager\Logs` e i backup in `Data\Backups`. Il parametro opzionale `Database:RootDirectory` permette di impostare una radice diversa per ambienti isolati; se assente, resta in uso ProgramData. `DatabaseInitializer` applica le migrations idempotenti con `Migrate` (mai `EnsureCreated`), abilita WAL e usa foreign keys, busy timeout e `synchronous=FULL`. Una migration pendente su un database esistente richiede prima il backup della Fase 3. Gli inserimenti di acquisto e di nuova versione ricetta sono salvati atomicamente con una singola chiamata `SaveChanges`/transazione.

Le migrations sono progressive:

1. `20261127201210_PersistenceFoundation`: baseline tecnica, senza tabelle gestionali.
2. `20261207184110_Phase4Inventory`: ingredienti, fornitori, acquisti e righe acquisto.
3. `20261207184959_Phase5RecipesFoodCost` per ricette, versioni e righe ricetta.
4. `20261220170410_Phase6Menu` per i piatti del menu.

Le chiavi esterne verso anagrafiche e versioni storiche usano `Restrict`: l'archiviazione è reversibile e i record referenziati non si possono cancellare fisicamente. Gli indici supportano ricerca per nome, filtro archiviati, date di acquisto, fornitore e consultazione degli ingredienti nelle righe.

I datastore restituiscono entità detached e usano `AsNoTracking` nelle letture. Ogni scrittura apre il proprio contesto; non vengono condivise istanze di `DbContext` tra chiamate o thread.

## Acquisti e prezzi storici

`Purchase` contiene data, fornitore e metadati inseriti manualmente. `PurchaseItem` conserva ogni riga con snapshot del nome, quantità e unità della confezione, prezzo unitario della confezione, totale riga e timestamp. Righe identiche non sono accorpate. Il nome storico non cambia quando l'anagrafica viene aggiornata.

Il prezzo per unità base è derivato da `PurchaseItem.LineTotal` e dalla quantità acquistata convertita nella famiglia base (grammi, millilitri o pezzi). Non esiste una tabella `IngredientPriceHistory`. Le variazioni percentuali sono derivate dal prezzo dell'acquisto precedente e non vengono persistite.

Le query filtrano nel database per ingrediente e data, quindi materializzano le sole righe candidate. La selezione dell'acquisto più recente e i tie-break cronologici sono ordinati in C#. Questa scelta evita le traduzioni non supportate dal provider SQLite di `ORDER BY DateTimeOffset`; la query economica non ordina `decimal` in SQLite. L'uso di tutta la cronologia candidata per gli ingredienti di una ricetta è corretto ma va profilato su dataset grandi nella Fase 10.

## Ricette e calcolo

Una `Recipe` contiene versioni numerate e immutabili ai fini storici. Ogni `RecipeVersion` registra data di efficacia, numero di porzioni, prezzo di vendita opzionale e `RecipeLine`. La riga conserva ID e nome ingrediente alla versione, quantità, unità e snapshot nutrizionale opzionale; i riferimenti FK restano per impedire cancellazioni distruttive.

Alla data richiesta, Application sceglie la versione efficace più recente e recupera per ogni ingrediente l'ultimo `PurchaseItem` con `PurchaseDate <= costDate`. Nessun acquisto futuro entra nei costi passati. Se manca un prezzo per almeno un ingrediente, totale e costo porzione restano non determinabili e la UI mostra gli ingredienti interessati.

Il `RecipeCostCalculator` riceve una mappa di prezzi già risolti e non conosce SQLite o la UI. In futuro il recupero potrà implementare un criterio alternativo (per esempio costo medio ponderato) mantenendo invariato il motore matematico. Al momento è implementato solo il criterio ultimo acquisto disponibile.

Il margine mostrato è prezzo di vendita meno costo degli ingredienti per porzione; non rappresenta utile netto o margine dopo manodopera, affitto, imposte e altri costi del ristorante.

## Menu e simulazioni

`MenuDish` conserva nome, riferimento alla ricetta, prezzo corrente per porzione in euro, stato di archiviazione e revisione. Il prezzo viene arrotondato ai centesimi con `AwayFromZero` e deve restare positivo. Il vincolo SQLite verifica il segno e la colonna TEXT preserva il decimale. La revisione è un token di concorrenza EF. Una modifica basata su una revisione superata richiede di ricaricare il menu.

`MenuService` sceglie la versione efficace alla data di analisi. Per isolare i rincari applica alla stessa composizione sia gli ultimi prezzi disponibili alla data di confronto sia quelli alla data di analisi. Il prezzo di vendita è quello attualmente salvato sul piatto, indipendente dal prezzo opzionale nella ricetta. Il confronto misura la variazione del costo unitario a composizione costante. Non ricostruisce il listino storico né le vendite effettive.

`MenuCostCalculator` prepara in memoria le righe per `RecipeCostCalculator`. La sostituzione riguarda una sola riga identificata per ID, mantenendo quantità, unità e famiglia. Le altre occorrenze dello stesso ingrediente non cambiano. Il calcolo non scrive sul database. La variazione di costo è il costo di analisi meno quello di confronto. La variazione di margine è il margine simulato meno quello di analisi. Entrambe usano importi per porzione a quattro decimali e restano assenti se manca uno dei termini.

## Unità e valori economici

Le conversioni automatiche operano solo dentro una famiglia: massa (mg/g/kg), volume (ml/l), conteggio (unità/pezzi). Massa e volume non si convertono senza densità specifica dell'ingrediente. Le conversioni sono calcolate in `decimal`.

SQLite/EF Core memorizza `decimal` come `TEXT`, preservando la rappresentazione senza passare per `double`. Le query non fanno confronti o ordinamenti monetari SQL. Il provider non supporta l'ordinamento SQL di `DateTimeOffset`, perciò l'ordinamento cronologico avviene sul client dopo il filtro di data nel database. I prezzi unitari sono derivati con `decimal`; i costi intermedi non sono arrotondati prima dell'output.

| Valore | Scala | Regola |
|---|---:|---|
| Prezzo di una confezione | 4 decimali | `AwayFromZero` all'inserimento |
| Totale riga acquisto | 2 decimali | prezzo confezione × numero confezioni, `AwayFromZero` |
| Totale e costo per porzione ricetta | 4 decimali | `AwayFromZero` |
| Food cost percentuale | 2 decimali | `AwayFromZero` |
| Prezzo suggerito | centesimi | arrotondamento per eccesso per non superare l'obiettivo |
| Nutrienti calcolati | 2 decimali | `AwayFromZero` |

Importi fiscali, IVA, arrotondamenti fattura e riconciliazione acquisti/fatture sono rinviati alla Fase 7; i costi presenti ora sono valori d'acquisto manuali.

## UI e gestione errori

La finestra WPF offre schede per ingredienti, fornitori, acquisti/storico, ricette/food cost, menu e backup. I ViewModel eseguono operazioni asincrone attraverso servizi applicativi, mostrano stato/errori leggibili e non mantengono contesti. Il salvataggio manuale è il percorso primario; non ci sono OCR, dati demo o modifiche autonome dell'AI.

## Backup, permessi e distribuzione

L'avvio riprova solo l'apertura e la configurazione WAL per SQLITE_CANTOPEN o una violazione di condivisione Windows. Le attese sono di 150, 300 e 600 ms. Il percorso resta fisso. Un errore persistente interrompe l'avvio con fase, percorso e codice SQLite esteso se disponibile. Backup e migrazioni sono esclusi dai tentativi automatici. Per le prove WPF la variabile di processo `RistoManager__Database__RootDirectory` isola anche i log di avvio.

Lo script dell'installer sostituisce le regole di accesso delle sole cartelle Data e Logs e fa ereditare ai discendenti le nuove regole, rimuovendo anche le eccezioni locali. SYSTEM e Administrators ricevono controllo completo, RistoManagerDataUsers riceve Modify. I collegamenti di tipo reparse point interrompono l'operazione. Prima della distribuzione verificare in macchina virtuale le ACL risultanti, anche su file preesistenti e con un secondo avvio dello script.

Il servizio della Fase 3 usa l'Online Backup API compatibile con WAL, verifica integrità e chiavi esterne, mantiene più copie e crea una copia di sicurezza prima del ripristino o di migrations rischiose. I test usano directory temporanee.

La policy approvata assegna `Modify` al gruppo locale Windows `RistoManagerDataUsers` solo su `Data` e `Logs`; l'installer dovrà eseguire `scripts/Set-RistoManagerDataAccess.ps1` da processo elevato passando gli account autorizzati. L'app non deve modificare ACL né richiedere elevazione a ogni avvio. Installer, pubblicazione self-contained, aggiornamenti, verifica ACL con account non amministratore e prova di disinstallazione sono ancora da completare.

## Verifiche e limiti attuali

- I test unitari esercitano conversioni, precisioni, costi, nutrienti, versioni e prezzi mancanti.
- I test d'integrazione applicano tutte le migrations a database SQLite temporanei e verificano storico ripetuto, snapshot, riferimenti, costi alla data, assenza di prezzi futuri, backup e PRAGMA.
- La build corrente è senza errori/avvisi; l'avvio WPF con le nuove schede è riuscito su SQLite temporaneo. Il percorso ProgramData resta non verificato dopo una precedente prova terminata con SQLite Error 14; dettagli nello stato del progetto.
- Non sono implementati fatture/OCR, spese, dashboard/report, AI locale e installer.
- Contesa prolungata, carichi elevati, recovery da terminazione forzata e ACL di distribuzione restano prove della Fase 10/11.
