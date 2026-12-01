# Architettura e decisioni tecniche

## Stato del documento

Questo documento descrive l'architettura richiesta e le decisioni tecniche verificate. La Fase 2 è consolidata nel commit `a9243a5`; la Fase 3 ha aggiunto il backup/ripristino SQLite, verificato con build e test automatici. In questa sessione l'avvio WPF runtime non è stato ripetuto per non scrivere nel database/log ProgramData. Il modello non contiene entità o tabelle gestionali; OCR e AI non sono implementati. La verifica ACL con un account Windows standard è ancora aperta. Le decisioni marcate **da validare** non sono implementazioni esistenti.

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

SQLite non ha un tipo decimale nativo. EF Core SQLite memorizza `decimal` come testo per conservare la rappresentazione esatta e traduce confronti e ordinamenti tramite `ef_compare` e la collation `EF_DECIMAL`; non configurare `HasConversion<double>()`. Le verifiche con EF Core 10.0.12 hanno riprodotto un ordinamento errato con cultura `it-IT`, perché la collation predefinita dipendeva dalla cultura corrente. `SqliteConnectionInterceptor` registra quindi confronti invariant-culture basati su `decimal.TryParse` e una collation totale che non lascia propagare errori managed dalla callback nativa. I test verificano round-trip, uguaglianza, confronto, ordinamento ad alta precisione e dati non numerici sotto cultura italiana.

Questa strategia evita conversioni approssimative e mantiene la precisione del tipo `decimal`. Non esistono ancora campi monetari applicativi: la scala/precisione ammessa e gli arrotondamenti di valuta, quantità, imponibile, imposta e riga dovranno essere definiti con i requisiti delle rispettive entità, prima di introdurle. I calcoli economici rimangono in C#; non affidare al database aggregazioni o calcoli di denaro. Il provider SQLite non applica le faccette di scala/precisione come un database con tipo `DECIMAL(p,s)`.

Il food cost storico usa ultimo prezzo a data. Il margine riportato è prezzo di vendita meno costo ingredienti, con denominazione esplicita “margine sugli ingredienti”; non è utile netto né tiene conto di personale, affitto, imposte o altre spese se non modellate.

## EF Core e ciclo di vita WPF

Infrastructure è l'unico progetto che configura EF Core e conosce il provider. `AddDbContextFactory<RistoManagerDbContext>` è registrato nel container singleton, ma ogni `CreateDbContext()` restituisce un contesto distinto da disporre al termine dell'operazione; non registrare né condividere un singleton `DbContext`. I ViewModel non conoscono né factory né context.

Usare migrations versionate; `EnsureCreated` non è compatibile con il flusso migrations e non va usato. `PersistenceFoundation` è una migration iniziale vuota: registra soltanto la versione tramite i metadati EF, senza tabelle applicative. Il modello gestionale sarà aggiunto quando i requisiti di Ingredienti/Fornitori/Acquisti saranno analizzati nella fase dedicata; non usare tabelle fittizie in produzione. La factory di design-time usa una directory temporanea e non il database del ristorante. L'inizializzatore applica le migration in modo idempotente e converte i guasti in `DatabaseInitializationException` con percorso e causa, registrati da Serilog.

EF Core/Microsoft.Data.Sqlite non offre I/O asincrono reale: gli API ADO.NET `Async` eseguono in modo sincrono. L'inizializzazione è quindi delegata a un worker tramite `Task.Run` prima di mostrare la finestra. Anche i futuri casi d'uso devono impedire l'esecuzione SQLite sul thread UI; non usare `Task.WhenAll` sullo stesso `DbContext`.

Percorsi previsti: DB `C:\ProgramData\RistoManager\Data\ristomanager.db`; log `C:\ProgramData\RistoManager\Logs`. **Decisione approvata:** l'installer userà il gruppo Windows locale `RistoManagerDataUsers`, vi aggiungerà gli account autorizzati e concederà `Modify` soltanto a `Data` e `Logs`; non concederà scrittura al gruppo integrato `Users`. Lo script `scripts/Set-RistoManagerDataAccess.ps1` prepara il provisioning e accetta `-WhatIf`; il parser e l'anteprima sono stati verificati, ma non è stata eseguita una modifica ACL reale né una prova con un account membro non amministratore. L'app crea le directory quando può scriverle e segnala gli errori, ma non eleva privilegi né modifica ACL a ogni avvio. La configurazione non dipende dalla cartella di installazione o del repository.

## SQLite, WAL e durabilità

Configurazione implementata e verificata: foreign keys abilitate via connection string; WAL attivato in modo idempotente durante l'inizializzazione; busy timeout predefinito di 5 secondi impostato sia per i comandi sia con `PRAGMA busy_timeout`; `synchronous=FULL` impostato su ogni connessione EF aperta. `FULL` privilegia la durabilità a costo di throughput; le prestazioni non sono state misurate con carico realistico. WAL consente lettori e writer con maggiore concorrenza, ma introduce file `-wal` e `-shm`; un backup ottenuto copiando solo il file `.db` aperto può omettere transazioni confermate.

**Decisione Fase 2:** usare `synchronous=FULL` per privilegiare la durabilità. Il test verifica il valore effettivo su una connessione SQLite; prove di carico e arresto anomalo non sono state eseguite, quindi il throughput resta da misurare prima del rilascio. Il busy timeout è configurabile e il suo valore è verificato; la contesa tra più processi deve ancora essere provata.

### Backup e ripristino (Fase 3)

`SqliteDatabaseBackupService` usa `Microsoft.Data.Sqlite.SqliteConnection.BackupDatabase`, che acquisisce lo snapshot SQLite includendo le scritture confermate ancora nel WAL; non copia il file attivo con API del filesystem. Le copie vengono prima create in un file temporaneo nella cartella di destinazione, sottoposte ai controlli e poi pubblicate con spostamento nello stesso volume. La copia di destinazione viene consolidata in un singolo file SQLite con journal `DELETE`; il database attivo resta in WAL.

La verifica esegue `PRAGMA integrity_check`, `PRAGMA foreign_key_check` e controlla la presenza della cronologia EF e la compatibilità degli identificativi delle migrations. Non richiede che ogni migration sia già applicata, così da poter ripristinare una copia legittima precedente; le migrations mancanti sono applicate solo dopo un backup preventivo. Il ripristino richiede conferma UI e crea sempre una copia di sicurezza dello stato attivo; se l'applicazione delle modifiche fallisce, prova a ripristinare la copia di sicurezza e comunica il percorso se anche il recupero fallisce.

Le copie gestite si trovano in `Data\Backups`. Impostazioni predefinite configurabili: backup automatico abilitato, intervallo 24 ore e conservazione delle 30 copie gestite più recenti. L'app controlla all'apertura della finestra e poi ogni ora se l'intervallo è trascorso. La rotazione non elimina le copie esterne e la destinazione esterna scelta dall'utente non viene sovrascritta.

Un errore del backup programmato viene mostrato/loggato ma non impedisce l'apertura della finestra. Un backup prima di una migration è invece un prerequisito: se non riesce, la migration non viene applicata. Non testare mai il ripristino sul database reale; la suite usa solo store temporanei. La verifica della Fase 3 non rende il prodotto pronto per dati reali: mancano lo schema gestionale e la verifica dell'installer/ACL.

## Avvio, host e logging

`RistoManager.UI` è il punto di composizione: crea host, registra i moduli, costruisce la finestra e chiude ordinatamente l'host. Le estensioni DI di Application, Infrastructure, AI e Documents sono richiamate dalla UI; AI e Documents non registrano ancora servizi. La UI prepara gli handler globali e un logger di bootstrap prima dell'avvio dell'host; costruzione e avvio dell'host sono protetti da gestione errori. Il logger prova ProgramData e ripiega su LocalApplicationData o sulla directory temporanea se non riesce a creare il sink condiviso.

Serilog registra file locali con rotazione giornaliera. `appsettings.json` contiene il nome applicazione e il timeout di chiusura dell'host; il livello Serilog e il sink file sono configurati nella composition root. Le eccezioni non devono essere nascoste con una generica continuazione: mostrare messaggi adatti, registrare dettagli tecnici e terminare in modo sicuro quando lo stato UI non è più affidabile.

## AI e documenti

Application prepara contesto ristretto usando casi d'uso e calcoli deterministici; il modulo AI invia il contesto a Ollama in locale con timeout, `CancellationToken`, limiti di input/risorse e fallback. L'app deve funzionare se il servizio è spento o assente.

Documents separa estrazione diretta del testo PDF, OCR locale e parsing deterministico. Le proposte estratte rimangono modificabili e non producono modifiche permanenti prima di revisione e conferma dell'utente. Documento sorgente e metadati devono poter essere consultati successivamente.

## Test

- **Unitari:** dominio e calcoli economici, conversioni, arrotondamenti, prezzi a data, casi senza prezzo, versioni ricetta e validazioni; nessun database reale.
- **Integrazione:** SQLite temporaneo isolato, inizializzazione/ripertura e riapplicazione migrations, PRAGMA, transazioni e precisione `decimal`. Le tabelle probe per verificare transazioni/decimal esistono soltanto nel database temporaneo del test. Vincoli relazionali, acquisti, query temporali e backup restano da testare quando sarà definito il modello.
- **UI/avvio:** risoluzione DI, gestione avvio/chiusura e percorsi con permessi realistici, quando l'infrastruttura di test lo consente.

Il commit `d2c0b65` conteneva due test vuoti. La Fase 1 ha aggiunto 5 test unitari e 6 test di percorsi. La Fase 2 ha verificato la baseline SQLite; la suite della Fase 3 estende i test d'integrazione a snapshot WAL, rotazione, copia esterna, verifica file corrotti, ripristino, applicazione di migrations mancanti e backup prima delle migrations. La solution contiene 5 test unitari e 25 test d'integrazione, tutti superati nella verifica registrata in `PROJECT_STATUS.md`; i test usano database temporanei e non modellano ancora dati gestionali. Il rollback dopo un errore simulato durante il ripristino è implementato ma non è coperto da una prova di guasto dedicata.

## Decisioni aperte prima dell'implementazione

1. Scale, precisione e arrotondamenti dei futuri campi economici; la baseline non contiene importi.
2. Snapshot economici/storici di `PurchaseItem`, aliquote e modifiche anagrafiche.
3. Rappresentazione delle versioni ricetta e metodo predefinito dei prezzi (ultimo acquisto; costo medio ponderato futuro).
4. Prove di carico per busy timeout 5s e `synchronous=FULL`; non eseguite in questa fase.
5. Integrazione dello script di provisioning nell'installer e prova ACL con un account membro non amministratore; policy approvata, anteprima verificata, esecuzione reale ancora da fare.
6. Prove di interruzione forzata e recovery su macchina di distribuzione; non sono comprese nella Fase 3 e servono prima del rilascio.
7. OCR locale e licenze/dimensione dei componenti documentali; sono scelte non ancora fatte.
8. Modello Ollama compatibile con hardware minimo; l'integrazione è opzionale e può arrivare dopo le funzioni gestionali.

## Riferimenti provider

- [Limitazioni SQLite EF Core](https://learn.microsoft.com/ef/core/providers/sqlite/limitations) e [mappature SQLite](https://learn.microsoft.com/ef/core/providers/sqlite/functions): mapping/testo e traduzioni `decimal` del provider.
- [Limitazioni asincrone Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/async): gli API asincroni eseguono in modo sincrono.
- [Backup SQLite di Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/backup) e [SQLite Online Backup API](https://sqlite.org/backup.html): snapshot coerenti del database aperto.
- [Issue EF Core #37432](https://github.com/dotnet/efcore/issues/37432) e [#38870](https://github.com/dotnet/efcore/issues/38870): dipendenza della collation dalla cultura e rischio di eccezioni nella callback; coperti dal comparatore locale e dai test.
- SQLite non supporta lo script di migration idempotente; prima di modifiche schema rischiose occorre uno script verificato e un backup della Fase 3.
