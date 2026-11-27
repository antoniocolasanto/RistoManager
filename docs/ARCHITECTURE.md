# Architettura e decisioni tecniche

## Stato del documento

Questo documento descrive l'architettura richiesta e le decisioni da applicare quando si implementano le fasi. Nel commit `d2c0b65` erano presenti solo progetti di base e una shell WPF; il working tree ora completa e verifica la Fase 1 con impostazioni runtime validate, percorsi locali, host WPF, logging, gestione del ciclo di vita e test. Il database, i casi d'uso gestionali, il modello di dominio, le migrations, il backup, l'OCR e l'AI non risultano implementati. Le decisioni marcate **da validare** non sono implementazioni esistenti.

## Strati e dipendenze

```text
WPF/UI (composition root)
  ├── Application ──> Core
  ├── Infrastructure ──> Application + Core
  ├── AI ──> Application + Core
  └── Documents ──> Application + Core

UnitTests ──> Application + Core
IntegrationTests ──> Infrastructure + Application + Core
```

- **Core:** entità, value object, regole, validazioni, conversioni e calcoli economici puri. Nessuna dipendenza da WPF, EF Core, SQLite, Serilog, Ollama o filesystem concreto.
- **Application:** casi d'uso, orchestrazione, DTO e contratti per persistenza/documenti/AI. Coordina le operazioni e applica i confini transazionali necessari.
- **Infrastructure:** EF Core, provider SQLite, implementazioni dei contratti e gestione tecnica del filesystem/backup.
- **UI:** finestre e ViewModel WPF/MVVM, navigazione, validazione e composition root. I ViewModel non interrogano il `DbContext`.
- **AI:** adapter opzionale verso Ollama; riceve solo contesto selezionato e calcolato da Application.
- **Documents:** importazione e conservazione dei documenti, estrazione diretta del testo, OCR locale e parsing.

La solution contiene i sei progetti applicativi e i due progetti di test previsti. Il verso attuale dei `ProjectReference` corrisponde ai confini indicati. `Core` non ha riferimenti a DI o a implementazioni esterne. La UI registra i moduli applicativi e tecnici; `AI` e `Documents` espongono ancora punti di estensione vuoti e non attivano funzioni.

## Modello dei dati previsto

Il modello va introdotto gradualmente. Il nucleo iniziale deve comprendere almeno ingredienti e categorie/unità, fornitori, acquisti e righe acquisto. Gli acquisti sono registrazioni immutabili di eventi economici; ogni `PurchaseItem` conserva quanto serve per ricostruire articolo, quantità, unità, confezione, prezzo e totali come erano al momento dell'acquisto. Gli stessi prezzi ripetuti rimangono righe distinte.

Non duplicare lo storico in una tabella prezzo separata. Le query storiche selezionano da `PurchaseItem` l'ultimo prezzo valido alla data di riferimento; la mancanza di un record precedente produce un costo non determinabile. Valuta snapshot/identificativi storici per preservare descrizione, unità e aliquote anche se l'anagrafica cambia.

Ricette e versioni devono poter ricostruire il costo passato quando le ricette cambiano. Fatture sono documenti distinti dagli acquisti ma possono collegarsi a fornitore e acquisto. Spese e riconciliazione devono evitare di sommare due volte lo stesso costo.

## Costi e unità di misura

I calcoli vivono in `Core` e accettano valori espliciti; non leggono la UI, il database o Ollama. Usare `decimal` e centralizzare precisione/arrotondamento documentando i confini (prezzo unitario, importo riga, imponibile/imposta/totale, costo ricetta, percentuali). Non arrotondare prematuramente i prezzi intermedi.

Le famiglie di conversione sono massa, volume e conteggio. Conversioni si eseguono solo all'interno della stessa famiglia; massa↔volume necessita densità dell'ingrediente con fonte/valore esplicito. Modello e calcoli devono distinguere quantità acquistata, unità di confezione e quantità normalizzata usata in ricetta.

SQLite non ha un tipo decimale nativo con semantica monetaria esatta. **Da validare prima della prima migration:** memorizzare importi in interi a scala fissa (definita per campo/unità di precisione) o scegliere un'altra rappresentazione esatta. Non usare floating point per dati monetari. Definire anche le regole di arrotondamento per valuta e imposte; verificare round-trip e query di ordinamento/confronto.

Il food cost storico usa ultimo prezzo a data. Il margine riportato è prezzo di vendita meno costo ingredienti, con denominazione esplicita “margine sugli ingredienti”; non è utile netto né tiene conto di personale, affitto, imposte o altre spese se non modellate.

## EF Core e ciclo di vita WPF

Infrastructure è l'unico progetto che configura EF Core e conosce il provider. Il `DbContext` deve essere breve e confinato a un caso d'uso/unità di lavoro. In WPF sono adatti `IDbContextFactory<TContext>` o scope brevi gestiti dai servizi applicativi; non registrare né condividere un singleton `DbContext`.

Usare migrations versionate; `EnsureCreated` non è compatibile con il flusso migrations e non va usato. Applicare migrazioni con gestione errori e, prima di una migrazione potenzialmente rischiosa, backup verificato. Aggiungere chiavi esterne, indici per query temporali e filtri frequenti, vincoli di integrità e strategia di concorrenza dopo aver definito il modello.

Percorsi previsti: DB `C:\ProgramData\RistoManager\Data\ristomanager.db`; log `C:\ProgramData\RistoManager\Logs`. Le directory devono essere create con permessi minimi necessari per l'utente dell'applicazione. La configurazione deve essere leggibile e non dipendere dalla cartella di installazione o del repository.

## SQLite, WAL e durabilità

Configurazione prevista da provare all'apertura di ogni connessione: foreign keys abilitate, WAL, busy timeout e livello di durabilità dichiarato. WAL consente lettori e writer con maggiore concorrenza, ma introduce file `-wal` e `-shm`; un backup ottenuto copiando solo il file `.db` aperto può omettere transazioni confermate.

**Proposta da validare con prove di carico e arresto anomalo:** usare `synchronous=FULL` per privilegiare la durabilità; misurare i tempi con il carico realistico prima del rilascio. Se si sceglie `NORMAL`, documentare esplicitamente il rischio di perdere le transazioni più recenti in caso di perdita di alimentazione, pur preservando la coerenza del database. Il busy timeout deve essere configurabile e verificato con più accessi concorrenti.

Per backup e ripristino usare una procedura SQLite coerente con WAL (ad esempio API di backup SQLite/EF provider o altra procedura validata), verificare integrità, mantenere più copie, permettere una destinazione esterna e richiedere conferma prima della sostituzione del database in ripristino. Mai testare il ripristino sul database reale.

## Avvio, host e logging

`RistoManager.UI` è il punto di composizione: crea host, registra i moduli, costruisce la finestra e chiude ordinatamente l'host. Le estensioni DI di Application, Infrastructure, AI e Documents sono richiamate dalla UI; AI e Documents non registrano ancora servizi. La UI prepara gli handler globali e un logger di bootstrap prima dell'avvio dell'host; costruzione e avvio dell'host sono protetti da gestione errori. Il logger prova ProgramData e ripiega su LocalApplicationData o sulla directory temporanea se non riesce a creare il sink condiviso.

Serilog registra file locali con rotazione giornaliera. `appsettings.json` contiene il nome applicazione e il timeout di chiusura dell'host; il livello Serilog e il sink file sono configurati nella composition root. Le eccezioni non devono essere nascoste con una generica continuazione: mostrare messaggi adatti, registrare dettagli tecnici e terminare in modo sicuro quando lo stato UI non è più affidabile.

## AI e documenti

Application prepara contesto ristretto usando casi d'uso e calcoli deterministici; il modulo AI invia il contesto a Ollama in locale con timeout, `CancellationToken`, limiti di input/risorse e fallback. L'app deve funzionare se il servizio è spento o assente.

Documents separa estrazione diretta del testo PDF, OCR locale e parsing deterministico. Le proposte estratte rimangono modificabili e non producono modifiche permanenti prima di revisione e conferma dell'utente. Documento sorgente e metadati devono poter essere consultati successivamente.

## Test

- **Unitari:** dominio e calcoli economici, conversioni, arrotondamenti, prezzi a data, casi senza prezzo, versioni ricetta e validazioni; nessun database reale.
- **Integrazione:** SQLite temporaneo isolato, migrations, vincoli, transazioni, storicizzazione di acquisti con prezzi uguali, query temporali, WAL/backup e ripristino.
- **UI/avvio:** risoluzione DI, gestione avvio/chiusura e percorsi con permessi realistici, quando l'infrastruttura di test lo consente.

Il commit `d2c0b65` conteneva due test vuoti. Nel working tree i test unitari verificano valori predefiniti e validazione delle impostazioni runtime; i test d'integrazione verificano risoluzione dei percorsi e creazione isolata delle directory temporanee. Sono passati 5 test unitari e 6 d'integrazione. Non verificano ancora migrations, database o comportamento di dominio, che non sono implementati.

## Decisioni aperte prima dell'implementazione

1. Scala esatta SQLite per prezzi unitari, quantità e importi; arrotondamenti fiscali e valuta.
2. Regole per snapshot economici/storici di `PurchaseItem`, aliquote e modifiche anagrafiche.
3. Rappresentazione delle versioni ricetta e metodo predefinito dei prezzi (ultimo acquisto; costo medio ponderato futuro).
4. Valore timeout SQLite e impostazione `synchronous` dopo prove sul carico reale.
5. Strategia concreta di backup, retention, verifica e ripristino, prima di conservare dati reali.
6. OCR locale e licenze/dimensione dei componenti documentali; sono scelte non ancora fatte.
7. Modello Ollama compatibile con hardware minimo; l'integrazione è opzionale e può arrivare dopo le funzioni gestionali.
