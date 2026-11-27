# Roadmap

Stato riferito alle verifiche del 27 novembre 2026. “Presente nel repository” indica solo codice o pacchetti trovati; una fase è completata solo con criteri d'uscita verificati. Il commit iniziale `d2c0b65` da solo non dimostrava il completamento della Fase 1, che è stata completata e verificata nel working tree.

| Fase | Obiettivo | Stato verificato |
|---|---|---|
| 0 | Requisiti e architettura | Specifica disponibile; documenti permanenti creati con questo audit. Decisioni di persistenza e durabilità ancora aperte. |
| 1 | Fondamenta WPF, MVVM, host/DI, log, errori e test | Completata nel working tree: build di tutti i progetti riuscita, 11 test superati, avvio WPF e scrittura del log verificati. |
| 2 | Database, modello dati, EF Core, SQLite e migrations | Non implementata. Il provider SQLite è solo un riferimento NuGet. |
| 3 | Backup e ripristino | Non implementata; deve precedere l'uso del database con dati reali. |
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

- Modello iniziale documentato e migration EF Core versionata; nessun `EnsureCreated`.
- DB creato nel percorso previsto fuori dall'installazione; directory e permessi provati con account standard.
- Foreign keys, WAL, busy timeout, durabilità, vincoli e indici sono configurati e testati.
- `DbContext` ha durata breve e ogni test usa DB temporaneo isolato.
- Scelta della scala monetaria e degli arrotondamenti approvata e coperta da test.

### Fase 3 — Backup e ripristino

- Backup manuale/automatico compatibile con WAL, rotazione di più copie e scelta di destinazione esterna.
- Verifica di integrità prima e dopo il backup; ripristino controllato con conferma e piano di recupero in caso di errore.
- Backup preventivo per migrazioni rischiose; prove di restore su copie isolate riuscite.
- Nessun utilizzo con dati reali prima del completamento di questa fase.

### Fase 4 — Anagrafiche e acquisti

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
- Permessi, aggiornamento con preservazione dati e disinstallazione senza cancellazione automatica del database provati.
- Strategia di versionamento e migrazione dati integrata con backup.

## Prossimo passo

La prossima fase è la **Fase 2**: progettare il modello dati iniziale, decidere rappresentazione monetaria e arrotondamenti, configurare EF Core/SQLite e creare migrations versionate con test su database temporanei. La Fase 3 (backup e ripristino verificati) deve essere completata prima di usare dati reali.
