# Architettura e decisioni tecniche

## Stato

Le fasi fino alla Fase 10 sono consolidate. La solution mantiene .NET 10, WPF, MVVM, CommunityToolkit.Mvvm, EF Core e SQLite. Build e 89 test superati. Lo stato dell'avvio WPF aggiornato è riportato in `PROJECT_STATUS.md`.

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
- **Documents** gestisce lettura ed esportazione dei file, OCR e parsing. **AI** implementa il client HTTP locale senza dipendenza da Infrastructure.

Non sono stati introdotti repository generici, mediator o ORM alternativi. `IDbContextFactory<RistoManagerDbContext>` crea un contesto breve per ogni operazione; ogni datastore smaltisce il proprio contesto. Un contesto EF non è mantenuto per la vita della finestra.

## Persistenza e schema

`AppDataPaths` centralizza il database predefinito in `C:\ProgramData\RistoManager\Data\ristomanager.db`, i log in `C:\ProgramData\RistoManager\Logs` e i backup in `Data\Backups`. Il parametro opzionale `Database:RootDirectory` permette di impostare una radice diversa per ambienti isolati; se assente, resta in uso ProgramData. `DatabaseInitializer` applica le migrations idempotenti con `Migrate` (mai `EnsureCreated`), abilita WAL e usa foreign keys, busy timeout e `synchronous=FULL`. Una migration pendente su un database esistente richiede prima il backup della Fase 3. Gli inserimenti di acquisto e di nuova versione ricetta sono salvati atomicamente con una singola chiamata `SaveChanges`/transazione.

Le migrations sono progressive:

1. `20261127201210_PersistenceFoundation`: baseline tecnica, senza tabelle gestionali.
2. `20261207184110_Phase4Inventory`: ingredienti, fornitori, acquisti e righe acquisto.
3. `20261207184959_Phase5RecipesFoodCost` per ricette, versioni e righe ricetta.
4. `20261220170410_Phase6Menu` per i piatti del menu.
5. `20261223011208_Phase7Invoices` per fatture, righe e associazioni con gli acquisti.

Le chiavi esterne verso anagrafiche e versioni storiche usano `Restrict`: l'archiviazione è reversibile e i record referenziati non si possono cancellare fisicamente. Gli indici supportano ricerca per nome, filtro archiviati, date di acquisto, fornitore e consultazione degli ingredienti nelle righe.

I datastore restituiscono entità detached e usano `AsNoTracking` nelle letture. Ogni scrittura apre il proprio contesto; non vengono condivise istanze di `DbContext` tra chiamate o thread.

## Acquisti e prezzi storici

`Purchase` contiene data, fornitore e metadati inseriti manualmente. `PurchaseItem` conserva ogni riga con snapshot del nome, quantità e unità della confezione, prezzo unitario della confezione, totale riga e timestamp. Righe identiche non sono accorpate. Il nome storico non cambia quando l'anagrafica viene aggiornata.

Il prezzo per unità base è derivato da `PurchaseItem.LineTotal` e dalla quantità acquistata convertita nella famiglia base (grammi, millilitri o pezzi). Non esiste una tabella `IngredientPriceHistory`. Le variazioni percentuali sono derivate dal prezzo dell'acquisto precedente e non vengono persistite.

Le query filtrano nel database per ingrediente e data, quindi materializzano le sole righe candidate. La selezione dell'acquisto più recente e i tie-break cronologici sono ordinati in C#. Questa scelta evita le traduzioni non supportate dal provider SQLite di `ORDER BY DateTimeOffset`; la query economica non ordina `decimal` in SQLite. Per ricette e report, `LatestPurchaseRows` opera nella stessa transazione di lettura dei chiamanti. Fino a 100 ingredienti cerca l’ultima data per ID con ordinamento decrescente. Oltre tale soglia usa il massimo per gruppo per evitare troppe ricerche separate. La soglia è una scelta implementativa. A parità di data prevalgono ora di creazione, ora di registrazione, numero riga e ID acquisto. Lo storico conserva tutti gli eventi e la UI sostituisce l’elenco in una sola notifica.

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

## Fatture e OCR locale

`Invoice` conserva il documento in `Invoices.Original` come BLOB e il testo di origine separato dalle correzioni. L'elenco proietta solo dati di sintesi. La selezione carica il dettaglio. Il backup SQLite include allegati e testo, con conseguente aumento di spazio occupato e tempi di copia. Le copie esportate sono esterne al backup. Evitare di registrare nei log il contenuto delle fatture.

`InvoiceLines` conserva quantità decimali, unità testuale, prezzo unitario a quattro decimali e importo e aliquota a due decimali. Importi di testata ai centesimi, arrotondamento AwayFromZero. Se presenti entrambi, imponibile e IVA devono sommarsi al totale. I valori sono trascritti e verificati dall'utente. Il modulo non calcola la fiscalità e non riconcilia automaticamente sconti, bolli o arrotondamenti. Non gestisce note di credito con totale negativo.

Una transazione inserisce testata, righe e collegamenti. Numero normalizzato in maiuscolo univoco per anno e fornitore. Ogni acquisto compare al massimo una volta in `InvoicePurchases`. Una fattura può collegare diversi acquisti del medesimo fornitore. Non è prevista suddivisione di un acquisto tra più fatture. Il report esclude il valore facciale della fattura dai costi.

### Importazione assistita dalla fattura

`InvoicePurchaseReview` costruisce l'anteprima tramite `Purchase.Create`. La corrispondenza proposta richiede un nome attivo univoco senza distinzione di maiuscole e una famiglia compatibile se nota. Le unità non riconosciute richiedono contenuto e unità espliciti. Per massa e volume si confronta la quantità totale in unità base. Per pezzi e confezioni si mantiene il numero fatturato e si verifica manualmente il contenuto. Non si presume una densità.

Il costo netto usa la precisione degli acquisti manuali. Si confronta con l'importo riga o, in mancanza, con quantità per prezzo quando disponibili. Il totale non può superare l'imponibile o, se assente, il totale documento. Le differenze residue e gli importi non verificabili sono segnalati. Il prezzo netto e i dati mancanti richiedono sempre la verifica dell'operatore.

`SqliteInvoiceStore.ImportAsync` acquisisce la transazione di scrittura prima dei controlli, rilegge l'eventuale documento archiviato, verifica fornitore, ingredienti e assenza di collegamenti. Blocca anche lo stesso riferimento manuale per fornitore e anno della fattura o dell'acquisto. Riferimenti assenti o diversi richiedono verifica manuale. Un solo salvataggio registra eventuale fattura nuova, acquisto, righe e collegamento. Il numero fattura diventa riferimento e le posizioni importate sono nelle note. Nessun nuovo schema né storico parallelo.

### Isolamento dei PDF e delle connessioni

La composition root fornisce a Documents il percorso dell'eseguibile. Con il parametro interno `--read-invoice-pdf`, il programma legge i byte da una pipe e restituisce testo e stato, senza aprire WPF, database o log. Il chiamante controlla il codice di uscita e può interrompere il processo con i suoi figli. In caso di errore rimane la compilazione manuale. Va mantenuto l'eseguibile nella distribuzione Windows. Il lettore autonomo senza percorso esegue la lettura direttamente per i test senza host.

Il ripristino e la pulizia dei database di prova usano `SqliteConnection.ClearPool` sulla propria stringa di connessione. Evitano così di chiudere connessioni inattive di altri archivi mentre è in corso un backup.

### Dipendenze e limiti

- [PdfPig 0.1.16](https://www.nuget.org/packages/PdfPig/0.1.16) (Apache-2.0) per il testo diretto. Per ogni pagina la lettura diretta è accettata con almeno 15 caratteri alfanumerici, una cifra e nessun carattere di sostituzione. Questa euristica può perdere dettagli in pagine con immagini e intestazione testuale. È disponibile la forzatura OCR.
- Windows.Data.Pdf rasterizza soltanto le pagine da riconoscere, con lato massimo di 2800 pixel. Windows.Graphics.Imaging verifica le dimensioni delle immagini. I due moduli Windows usano `net10.0-windows10.0.19041.0`.
- [TesseractOCR 5.5.4](https://www.nuget.org/packages/TesseractOCR/5.5.4) (Apache-2.0) fornisce il programma nativo e Leptonica. Questa versione è compatibile con le dipendenze Microsoft.Extensions 10. Il modello [ita.traineddata](https://github.com/tesseract-ocr/tessdata_fast/tree/87416418657359cb625c412a48b6e1d6d41c29bd) è distribuito con la licenza Apache-2.0 in tessdata. SHA-256 `B8F89E1E785118DAC4D51AE042C029A64EDB5C3EE42EF73027A6D412748D8827`. Le licenze native vengono copiate nella build.
- OCR in processo separato con input e output tramite pipe, lingua italiana, limite OpenMP di due thread. Lettura sequenziale, 20 MiB, 15 pagine PDF, 25 megapixel per foto, 200.000 caratteri e timeout cooperativo di due minuti. Le chiamate sincrone a PdfPig possono ritardare la cancellazione. Il parser privilegia etichette italiane e righe su una sola linea con descrizione, quantità e unità in entrambi gli ordini, prezzo, importo e IVA facoltativa.

## Spese e report

La migration `Phase8Expenses` introduce le spese con collegamento facoltativo a fattura, revisione per la concorrenza e annullamento logico. Importi positivi in decimal, arrotondati a due cifre con AwayFromZero e salvati come testo. La revisione blocca le modifiche obsolete. La transazione verifica il residuo su tutte le date, escludendo la spesa in modifica. Il limite è l’imponibile, altrimenti il totale meno IVA o, se manca anche l’IVA, il lordo con avviso. Il vincolo vale anche importando merci dalla fattura già archiviata. A parità di fattura, data, descrizione e importo una seconda spesa attiva viene rifiutata. Il controllo aggregato non identifica semanticamente la stessa voce descritta in modi diversi o senza collegamento.

`SqliteReportStore` legge una vista coerente in transazione differita, senza allegati. `ReportService` somma le righe acquisto e le spese attive per data di movimento, estremi inclusi. Mostra i mesi con movimenti. I prezzi vengono confrontati in €/kg, €/l o €/pz. La variazione usa l’ultimo evento del periodo rispetto all’ultimo precedente o al primo del periodo se distinto. Una base nulla o zero rende la percentuale indeterminata. Il confronto fornitori usa il prezzo più recente di ciascuno nel periodo. Lo scarto dal minimo richiede almeno due fornitori.

Menu attivo e listino corrente con versione della ricetta e ultimo costo disponibili entro la data finale. Il margine sugli ingredienti non consente di stimare l’utile. Il CSV riusa il report visualizzato, con separatore punto e virgola, decimali italiani, date ISO, campi mancanti vuoti e protezione dai prefissi di formula nei testi. La scrittura crea un file nuovo senza sovrascrivere file esistenti.

## Assistente facoltativo

La scheda WPF parte disattivata a ogni avvio. `AssistantService` prepara un riepilogo dal `ReportService` in sola lettura. La selezione per parole chiave italiane privilegia spese, fornitori, menu e prezzi. Per le altre domande mostra la panoramica acquisti. Il periodo deriva dai campi data. La variazione delle spese confronta il periodo precedente di pari durata. I fornitori sono raggruppati per ID ingrediente e si mostrano i due prezzi migliori. Il contesto contiene al massimo sei voci di dettaglio. I dati rimangono quelli della preparazione fino al successivo aggiornamento.

Solo dopo conferma dell’utente viene passato a `ILocalAssistant` il riepilogo visibile con domanda e date. Sono esclusi allegati, riferimenti documento, note e recapiti. Possono essere inclusi nomi dei fornitori e testi inseriti dall’utente. Nessun comando, strumento, scrittura, storico conversazioni o esecuzione della risposta. Domande e risposte non vengono registrate nei log applicativi.

`OllamaClient` usa HttpClient su loopback IPv4, porta 11434 fissa, senza proxy, cookie o redirect. Usa [tags](https://docs.ollama.com/api/tags) e [show](https://docs.ollama.com/api/show) per verificare il modello GGUF locale e scartare indicatori di modelli remoti prima della [chat](https://docs.ollama.com/api/chat). Il processo locale è un confine di fiducia. RistoManager non controlla la configurazione o i log del server.

Una richiesta alla volta, 4 s per la connessione, 6 s per l’elenco, 90 s per l’inferenza inclusa la verifica. Massimo 400 caratteri di domanda e 3000 di anteprima. Richiesti 4096 token di contesto, 320 di risposta, due thread CPU e rilascio del modello a fine richiesta. Limiti delle risposte HTTP di 512 KiB per metadati e 32 KiB per chat. Nessuna garanzia sul consumo effettivo di RAM o GPU del server. Errori e cancellazione conservano il riepilogo.

## UI e gestione errori

La finestra WPF offre schede per ingredienti, fornitori, acquisti/storico, ricette/food cost, menu, fatture, spese, dashboard, report, assistente e backup. I ViewModel eseguono operazioni asincrone attraverso servizi applicativi, mostrano stato/errori leggibili e non mantengono contesti. Il salvataggio manuale è il percorso primario; non ci sono dati demo o modifiche autonome dell'AI.

## Backup, permessi e distribuzione

L'avvio riprova solo l'apertura e la configurazione WAL per SQLITE_CANTOPEN o una violazione di condivisione Windows. Le attese sono di 150, 300 e 600 ms. Il percorso resta fisso. Un errore persistente interrompe l'avvio con fase, percorso e codice SQLite esteso se disponibile. Backup e migrazioni sono esclusi dai tentativi automatici. Per le prove WPF la variabile di processo `RistoManager__Database__RootDirectory` isola anche i log di avvio.

Lo script dell'installer sostituisce le regole di accesso delle sole cartelle Data e Logs e fa ereditare ai discendenti le nuove regole, rimuovendo anche le eccezioni locali. SYSTEM e Administrators ricevono controllo completo, RistoManagerDataUsers riceve Modify. I collegamenti di tipo reparse point interrompono l'operazione. Prima della distribuzione verificare in macchina virtuale le ACL risultanti, anche su file preesistenti e con un secondo avvio dello script.

Il servizio della Fase 3 usa l'Online Backup API compatibile con WAL, verifica integrità e chiavi esterne, mantiene più copie e crea una copia di sicurezza prima del ripristino o di migrations rischiose. I test usano directory temporanee.

La policy approvata assegna `Modify` al gruppo locale Windows `RistoManagerDataUsers` solo su `Data` e `Logs`; l'installer dovrà eseguire `scripts/Set-RistoManagerDataAccess.ps1` da processo elevato passando gli account autorizzati. L'app non deve modificare ACL né richiedere elevazione a ogni avvio. Il launcher richiede conferma esplicita di un account Windows risolto come utente. I membri preesistenti restano invariati. Prima delle modifiche lo script verifica i percorsi, i collegamenti e la risoluzione degli account. Il provisioning e il runtime Visual C++ sono esterni alla transazione MSI.

### Pacchetto Windows x64

La build genera Setup.exe con manifest requireAdministrator, un MSI nativo Windows Installer per macchina e gli strumenti di compilazione di Windows. Il launcher usa .NET Framework del sistema operativo. RistoManager.UI usa .NET 10 incluso nel pacchetto, con content root fissata alla cartella dell’eseguibile. Lo schema aggiornabile, i dati e i log restano in ProgramData. Il pacchetto MSI contiene soltanto i file programma e crea il collegamento nel menu Start. Il codice di aggiornamento è stabile tra versioni. Dettagli, dipendenze, vincoli e controlli in [DISTRIBUZIONE.md](DISTRIBUZIONE.md). Il comportamento su macchina pulita non è ancora convalidato.

### Controlli della Fase 10

All’avvio di un archivio esistente e nella verifica delle copie, `DatabaseSchemaGuard` confronta la cronologia con un prefisso non vuoto delle migrations note. Usa il modello EF della versione dichiarata per verificare tabelle e colonne. Viste e trigger sono rifiutati perché lo schema attuale non li prevede. Rivalutare questa regola prima di introdurli. Le connessioni EF e di verifica disabilitano [trusted_schema](https://sqlite.org/pragma.html#pragma_trusted_schema). I controlli strutturali non provano l’autenticità di un file.

Il ripristino usa la [SQLite Backup API](https://sqlite.org/backup.html) per consolidare una copia temporanea locale e validarla prima di intervenire sul database corrente. La rotazione riconosce solo nomi gestiti con data, tipo e GUID ed esclude i reparse point. Durante il ripristino viene rinviata fino alla verifica finale e dà precedenza alla copia di sicurezza e all’originale selezionato. Il nome del file non equivale a una prova di provenienza. In caso di mancato recupero conservare la copia di sicurezza indicata dall’app.

`DatabaseSession` coordina le istanze aggiornate tramite handle Windows su due file accanto al database. Il file `.maintenance` serializza avvio e fase critica del ripristino. Il file `.sessions` è aperto in lettura condivisa per la durata della sessione. Un controllo esclusivo precede migrazioni pendenti e sostituzione del database. Gli handle vengono rilasciati dal sistema alla terminazione. Strumenti esterni e vecchie versioni non partecipano a questo protocollo. La UI impedisce operazioni concorrenti durante il ripristino e si chiude al successo.

CSV pubblicato da un file temporaneo nella cartella di destinazione senza sovrascrittura. I log ruotano su base giornaliera o intorno a 10 MiB, con limite di 31 file. Gli errori ordinari di menu, spese, report e backup manuali registrano il tipo di errore. Percorsi tecnici possono rimanere nella diagnostica di avvio, manutenzione e recupero critico. Proteggere log, database, CSV e copie anche fuori dal PC.

## Verifiche e limiti attuali

- I test unitari esercitano conversioni, precisioni, costi, nutrienti, versioni e prezzi mancanti.
- I test d'integrazione applicano tutte le migrations a database SQLite temporanei e verificano storico ripetuto, snapshot, riferimenti, costi alla data, assenza di prezzi futuri, backup e PRAGMA.
- La build corrente è senza errori/avvisi; l'avvio WPF con le nuove schede è riuscito su SQLite temporaneo. Il percorso ProgramData resta non verificato dopo una precedente prova terminata con SQLite Error 14; dettagli nello stato del progetto.
- Restano le verifiche sulle macchine di destinazione e la distribuzione.
- La prova di carico e il recupero del WAL dopo la terminazione di un processo sono descritti in PROJECT_STATUS.md. Restano prove di lunga durata ed ACL su installazione pulita.
