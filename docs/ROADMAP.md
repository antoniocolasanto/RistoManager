# Roadmap

Stato aggiornato al 24 dicembre 2026. Una fase è indicata come completata solo dopo aver verificato il codice e i criteri d'uscita. Le fasi fino alla Fase 10 sono consolidate.

| Fase | Obiettivo | Stato verificato |
|---|---|---|
| 0 | Requisiti e architettura | Documentazione permanente presente e aggiornata. |
| 1 | Fondamenta WPF, MVVM, host/DI, log, errori e test | Completata; commit `b8492ad`, build, 11 test e avvio WPF precedentemente verificati. |
| 2 | EF Core, SQLite, migrations e inizializzazione | Completata; commit `a9243a5`, build e 19 test verificati; baseline tecnica senza tabelle demo. |
| 3 | Backup e ripristino | Completata; commit `c1b8886`, build e 30 test verificati; runtime iniziale WPF verificato. |
| 4 | Ingredienti, fornitori, acquisti e storico prezzi | Consolidata con la migration `20261207184110_Phase4Inventory`; build, test, salvataggi da WPF e riapertura verificati con SQLite temporaneo. |
| 5 | Ricette, unità e food cost | Consolidata con la migration `20261207184959_Phase5RecipesFoodCost`; build, test, salvataggi da WPF e riapertura verificati con SQLite temporaneo. |
| 6 | Menu, marginalità e simulazioni | Consolidata. Verificati WPF, simulazioni e aggiornamento da Fase 5 su SQLite temporaneo. |
| 7 | Fatture, documenti e OCR locale | Consolidata. Prove su documenti sintetici e database isolati. |
| 7.1 | Acquisti assistiti da fattura | Consolidata. Verificati WPF, storico, annullamento, concorrenza e atomicità con dati sintetici. |
| 8 | Spese, dashboard e report | Consolidata in `e7b1390` dopo collaudo SQLite isolato e WPF. |
| 9 | Assistente Ollama locale opzionale | Consolidata in `6e9c5d2` dopo prove WPF con e senza Ollama. |
| 10 | Consolidamento, sicurezza, prestazioni e test | Consolidata in `d96e52d`. Restano le verifiche sul PC di destinazione. |
| 11 | Installer, aggiornamenti e distribuzione | Installer 0.11.0 generato e ispezionato. Collaudo di installazione, aggiornamento, disinstallazione e ACL in VM ancora aperto. |

## Fase 4 — criteri e risultato

- Anagrafiche ingredienti e fornitori modificabili e archiviabili senza cancellazioni fisiche.
- Inserimento manuale di `Purchase` e `PurchaseItem`, con riferimento a fornitore e ingrediente e snapshot del nome acquistato.
- Ogni acquisto e riga sono conservati anche con prezzi identici; nessuna tabella prezzo duplicata.
- Ricerca, storico consultabile, confronto fornitori e variazione percentuale rispetto all'acquisto precedente.
- Unità e quantità di confezione validate per famiglia; conversioni massa-volume rifiutate senza densità.
- Migrations e vincoli relazionali verificati su SQLite temporaneo isolato.
- Stato attuale: implementato e coperto dai test; le schede WPF sono state caricate con database temporaneo. Il percorso ProgramData non è stato usato nel test runtime.

## Fase 5 — criteri e risultato

- Ricette con porzioni, righe e versioni datate, senza sovrascrivere le versioni storiche.
- Snapshot di nome e nutrienti dell'ingrediente per riprodurre le versioni passate.
- Costo deterministico in `decimal`, costo totale/per porzione, food cost, margine ingredienti e prezzo suggerito.
- Prezzo storico più recente alla data richiesta; nessun prezzo futuro; prezzo mancante esplicitamente non determinabile.
- Nutrienti calcolati quando i valori necessari sono presenti; costi passati calcolati con la versione efficace in quella data.
- Il motore riceve i prezzi risolti separatamente: in futuro sarà possibile aggiungere un criterio di costing senza riscrivere i calcoli. Per ora è implementato solo l'ultimo acquisto disponibile.
- Stato attuale: implementato e coperto dai test; le schede WPF sono state caricate con database temporaneo. Il percorso ProgramData non è stato usato nel test runtime.

## Verifiche e limiti attuali

- Riprodotto e gestito il codice 14 su percorsi temporanei, con recupero automatico in caso di impedimento transitorio. Causa dell'episodio originale ancora da verificare.
- Script ACL aggiornato e analizzato sintatticamente senza eseguirlo. Prova con account standard prevista in macchina virtuale in Fase 11.

- Build completa: 8 progetti, 0 avvisi e 0 errori.
- Suite: 61 test d'integrazione e 28 test unitari superati.
- WPF: avvio visibile riuscito con `RistoManager__Database__RootDirectory` diretto a uno store SQLite temporaneo; inserimento di dati di prova e controlli dei risultati descritti in PROJECT_STATUS.md.
- La verifica sul percorso predefinito aveva mostrato SQLite Error 14 e non è stata ripetuta sul database ProgramData durante questa sessione.
- L'ACL osservata su ProgramData concede `Write` a `BUILTIN\Users`, difformemente dalla policy approvata. Correggere tramite provisioning installer, non all'avvio dell'app.

## Fase 6 — Menu e simulazioni

- Prezzi dei piatti, costo, food cost e margine sugli ingredienti distinti dall'utile effettivo.
- Simulazioni di sostituzione ingredienti e prezzi senza alterare ricette o versioni definitive.

- Verificati archiviazione reversibile, protezione da aggiornamenti obsoleti e backup prima della migrazione del menu.

## Fase 7 — Fatture e OCR

- `Invoice` distinta da `Purchase`, documento conservato e associazioni che evitano doppi conteggi.
- Importazione PDF/immagini, estrazione diretta del testo quando possibile, OCR locale e parsing deterministico.
- Dati estratti modificabili e confermati prima del salvataggio; inserimento manuale sempre disponibile.

## Fase 7.1 — Importazione assistita

- Revisione da bozza o archivio, scelta esplicita delle righe, abbinamento a ingredienti attivi e verifica delle confezioni.
- Conferma atomica e protezione dai duplicati. I prezzi uguali restano eventi distinti e alimentano i costi alla data di acquisto.
- Nessuna modifica dello schema della Fase 7. Verifiche e limiti in PROJECT_STATUS.md.

## Risultati e criteri delle fasi successive

### Fase 8 — Spese, dashboard e report

- Spese per categoria e periodo con regole anti-duplicato rispetto agli acquisti.
- Verificati filtri inclusivi, aggregazioni mensili, confronto prezzi normalizzati e fornitori, costi e margini del menu e CSV.
- Provati aggiornamento dal modello della Fase 7 con copia preventiva, concorrenza sul residuo e collaudo WPF con dati sintetici.

### Fase 9 — Assistente AI

- Ollama facoltativo e isolato; contesto preparato dall'Application usando dati controllati e calcoli C#.
- Verificati riepiloghi offline, anteprima, filtri sui modelli, limiti, cancellazione e risposta reale con llama3. Dettagli e limiti in PROJECT_STATUS.md.

### Fase 10 — Consolidamento

- Test su migrazioni, backup/ripristino, dati storici, concorrenza e input limite.
- Revisione di sicurezza, privacy locale, logging, prestazioni, accessibilità e recupero guasti.
- Provati recupero dopo interruzione di un processo, 100 scritture concorrenti distribuite su quattro operatori, 20.000 righe di storico, backup a rotazione, schema incompleto e seconda istanza. Verificati focus tra i campi data e disabilitazione della navigazione durante il ripristino.
- Le misure e i limiti delle prove locali sono in PROJECT_STATUS.md. Rimangono prove prolungate, verifica con lettore di schermo, account standard e ACL su installazione pulita prima della distribuzione.

### Fase 11 — Distribuzione

- Verificati pubblicazione win-x64 autonoma, risorse del setup, 471 file MSI, percorsi risolti da Windows Installer, avvio ripetuto e OCR su dati isolati.
- Da verificare in macchina pulita senza SDK/IDE secondo [DISTRIBUZIONE.md](DISTRIBUZIONE.md).
- Invocazione elevata di `scripts/Set-RistoManagerDataAccess.ps1`: `RistoManagerDataUsers` riceve `Modify` solo su `Data` e `Logs`, senza scrittura al gruppo integrato `Users`; prova con account autorizzato non amministratore.
- Criteri aperti per il rilascio commerciale. Provare aggiornamenti e disinstallazione con conservazione dei dati, migrazioni con backup e recupero, controllare licenze e firmare i pacchetti.
