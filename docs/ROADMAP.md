# Roadmap

Stato riferito alle verifiche del 1 dicembre 2026. “Presente nel repository” indica solo codice o pacchetti trovati; una fase è completata solo con criteri d'uscita verificati. La Fase 2 è consolidata in `a9243a5`. La policy ACL approvata è documentata; il provisioning dall'installer e la prova con un account Windows standard restano aperti.

| Fase | Obiettivo | Stato verificato |
|---|---|---|
| 0 | Requisiti e architettura | Requisiti e documenti permanenti disponibili. Le decisioni sul modello gestionale, sulle scale monetarie e sulle query storiche restano assegnate alle fasi che introducono tali dati. |
| 1 | Fondamenta WPF, MVVM, host/DI, log, errori e test | Completata e consolidata in `b8492ad`: build, 11 test e avvio WPF verificati. |
| 2 | Fondazione locale EF Core, SQLite e migrations | Infrastruttura implementata e verificata: build senza avvisi, 19 test, migration di baseline e avvio WPF. Nessuna entità gestionale o tabella dimostrativa. Policy ACL approvata (`RistoManagerDataUsers`) e script di provisioning con anteprima verificata; esecuzione reale e verifica con account standard restano da fare con l'installer. Nessun dato reale va inserito. |
| 3 | Backup e ripristino | Implementata; build senza avvisi/errori e 30 test superati. Il progetto WPF compila; l'avvio runtime non è stato ripetuto perché scrive su ProgramData. I dati reali restano vietati finché non saranno completate le funzioni gestionali e la verifica ACL. |
| 4 | Ingredienti, fornitori, acquisti e storico prezzi | Non implementata. |
| 5 | Ricette, unità e food cost | Non implementata. |
| 6 | Menu, marginalità e simulazioni | Non implementata. |
| 7 | Fatture, documenti e OCR locale | Non implementata. |
| 8 | Spese, dashboard e report | Non implementata. |
| 9 | Assistente AI locale opzionale | Non implementata. |
| 10 | Consolidamento, sicurezza, prestazioni e test | Non implementata. |
| 11 | Installer, aggiornamenti e distribuzione | Non implementata. |

## Criteri di completamento

### Fase 0 — Requisiti e architettura

- Requisiti funzionali e non funzionali conservati in `docs/REQUIREMENTS.md`.
- Confini, dipendenze e scelte aperte descritti in `docs/ARCHITECTURE.md`.
- Nessuna tecnologia principale sostituita senza approvazione.

### Fase 1 — Fondamenta applicative

- Tutti i progetti della solution compilano e la shell WPF si avvia su Windows con una configurazione riproducibile.
- DI registra tutti e soli i moduli effettivamente usati; avvio e chiusura ordinati.
- Log e directory gestiscono permessi e guasti senza impedire un errore comprensibile all'utente.
- Eccezioni UI, host e task hanno comportamento documentato; niente errori silenziati in condizioni non sicure.
- Test di base non vuoti e flusso restore/build/test riproducibile da PowerShell.

### Fase 2 — Database e migrations

- `DbContext`, factory singleton di contesti brevi e migration EF Core di baseline versionata; nessun `EnsureCreated`.
- Il database viene inizializzato nel percorso previsto e riaperto; la baseline non crea tabelle applicative. Il modello Ingredienti/Fornitori/Acquisti resta alle fasi in cui i relativi requisiti vengono implementati, evitando entità fittizie o un modello anticipato.
- Foreign keys, WAL, busy timeout, `synchronous=FULL`, gestione errori e idempotenza sono verificati con SQLite.
- Ogni test di persistenza usa un file temporaneo isolato; la migration viene applicata e riapplicata.
- La memorizzazione `decimal` conserva precisione in `TEXT`; confronto e ordinamento usano funzioni invariant-culture verificate. Le scale e gli arrotondamenti dei singoli campi economici saranno definiti quando si introdurranno quei campi.
- Policy approvata: `RistoManagerDataUsers` riceve `Modify` solo su `Data` e `Logs`; il gruppo integrato `Users` non riceve scrittura. `scripts/Set-RistoManagerDataAccess.ps1` è disponibile e ha superato parser e anteprima `-WhatIf`; l'installer della Fase 11 dovrà invocarlo e verificare un account non amministratore.

### Fase 3 — Backup e ripristino

- Backup manuali locali e su destinazione selezionata; copie gestite in `Data\Backups`, con policy configurabile (predefinito: automatico ogni 24 ore, 30 copie conservate).
- Backup automatico controllato all'apertura della finestra e poi periodicamente, senza impedire l'apertura del gestionale se il backup programmato fallisce; errore mostrato nella UI e registrato.
- Copia consistente da SQLite Online Backup API compatibile con WAL, verifica `integrity_check`, `foreign_key_check` e compatibilità della cronologia migrations; il file pubblicato è completato in un file temporaneo e spostato solo dopo la verifica.
- Ripristino selezionato e confermato dall'utente, validato prima di toccare il database attivo; creazione di una copia di sicurezza, migrazioni necessarie, verifica finale e recupero automatico in caso di errore.
- Backup obbligatorio prima di applicare migrations a un database già esistente; se fallisce, l'inizializzazione si interrompe senza applicare la migration.
- Test d'integrazione con database temporanei isolati; non testare mai il ripristino sul database ProgramData.
- La fase tecnica di backup è verificata con test SQLite. Non inserire dati reali: schema gestionale, installer e verifica ACL con account standard sono ancora mancanti.

### Fase 4 — Anagrafiche e acquisti

- Definire e versionare il primo schema applicativo dopo l'analisi puntuale dei requisiti degli ingredienti, fornitori, acquisti e righe.
- Ingredienti archiviabili senza perdita dei riferimenti, fornitori e recapiti, inserimento/modifica/ricerca.
- Purchase e PurchaseItem registrano ogni evento e mantengono le righe anche a prezzo invariato.
- Query per data/fornitore, confronto e rincari verificati con test SQLite.
- Inserimento manuale completo e validazione degli input.

### Fase 5 — Ricette e food cost

- Conversioni delle unità per famiglia e densità esplicita per massa/volume.
- Ricette/porzioni/nutrizione e costi calcolati con `decimal` e arrotondamenti documentati.
- Prezzi storici “as of” senza leakage futuro e stato indeterminabile senza acquisti validi.
- Versioni ricetta e metodo di costing sufficienti per riprodurre analisi passate.

### Fase 6 — Menu e simulazioni

- Prezzi dei piatti, costo, food cost e margine sugli ingredienti distinti dall'utile.
- Modifiche simulate senza alterare dati definitivi; scenari testati.

### Fase 7 — Fatture e OCR

- Fattura distinta da acquisto, documento conservato e associazioni senza doppi conteggi.
- Import PDF/immagini, estrazione testo quando disponibile, OCR locale e parsing strutturato.
- Tutti i campi estratti sono correggibili; salvataggio soltanto dopo conferma; inserimento manuale funzionante.

### Fase 8 — Spese, dashboard e report

- Spese per categoria/periodo con regole di riconciliazione anti-duplicato.
- Dashboard con indicatori derivati solo da dati disponibili, filtri temporali ed esportazione verificata.

### Fase 9 — Assistente AI

- Ollama è opzionale; contesto ristretto generato da Application e calcoli C#.
- Timeout, cancellazione, errori, limiti di risorse e UI non bloccante verificati; nessuna scrittura AI.

### Fase 10 — Consolidamento

- Test unitari/integrativi sui flussi critici, inclusi migrazioni, backup, dati storici e concorrenza.
- Revisione sicurezza, privacy locale, logging, prestazioni, accessibilità e recupero guasti.
- Documentazione e comportamento coerenti; nessun indicatore inventato.

### Fase 11 — Distribuzione

- Pubblicazione self-contained e installer su macchina Windows pulita senza SDK/IDE.
- Invocazione elevata di `scripts/Set-RistoManagerDataAccess.ps1` per creare/verificare `RistoManagerDataUsers`, aggiungere gli account autorizzati e limitare `Modify` a `Data` e `Logs`; prova con account membro non amministratore.
- Aggiornamento con preservazione dati e disinstallazione senza cancellazione automatica del database provati.
- Strategia di versionamento e migrazione dati integrata con backup.

## Prossimo passo

La Fase 3 è implementata; build e test sono verificati. L'avvio WPF runtime non è stato ripetuto in questa sessione per non scrivere nel database e nei log ProgramData. Il passo successivo proposto è analizzare il modello per la Fase 4 (ingredienti, fornitori, acquisti e storico prezzi), previa conferma dell'utente. La verifica ACL con un account standard resta aperta; non inserire dati reali.
