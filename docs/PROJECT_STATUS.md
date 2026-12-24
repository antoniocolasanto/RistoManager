# Stato del progetto

## Verifica corrente

- **Data:** 24 dicembre 2026 (Europe/Warsaw).
- **Repository:** branch `main`, commit di base `d96e52d` (Fase 10).
- **Fase 7.1** — Importazione assistita pubblicata su main.
- **Fase 8** — Spese, dashboard e report pubblicati su main.
- **Fase 9** — Assistente facoltativo pubblicato su main.
- **Fase 10** — Consolidamento pubblicato su main.
- **Fase 11** — Pacchetto di collaudo 0.11.0 generato localmente. Rilascio commerciale non convalidato.
- **Build:** tutti gli 8 progetti della solution compilano con 0 avvisi e 0 errori.
- **Test:** 61 test d'integrazione con SQLite reale e 28 test unitari superati.
- **WPF:** avvio visibile verificato con database SQLite temporaneo isolato; le schede delle Fasi 4, 5 e 6 vengono caricate. Inserimenti, modifiche, archiviazioni e calcoli sono stati provati con dati sintetici senza accedere al database ProgramData.
- **Migrations:** sono presenti la migration baseline e le cinque migrations delle Fasi 4–8. `has-pending-model-changes` ha riportato che il modello EF corrisponde allo snapshot.

La Fase 1 è consolidata nel commit `b8492ad`; la Fase 2 nel commit `a9243a5`; la Fase 3 nel commit `c1b8886`. Le Fasi 4 e 5 risultano implementate, verificate e consolidate insieme.

## Risultati delle verifiche

Il 24 dicembre la build degli 8 progetti e la suite sono riuscite con SDK 10.0.405. I comandi usano il profilo CLI temporaneo e il ripristino dei pacchetti già disponibile.

```powershell
dotnet build RistoManager.slnx --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false
dotnet test RistoManager.slnx --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false --no-build
```

I quattro nuovi test di integrazione usano soltanto directory temporanee. Una cartella al posto del file SQLite riproduce il codice 14. Se l'ostacolo sparisce al primo tentativo fallito, l'avvio riesce sul percorso originale. Se persiste, viene segnalato senza cancellarlo. Un blocco esclusivo Windows durante l'aggiornamento dalla baseline aveva provocato il codice 8 in migrazione. Ora il controllo iniziale attende il rilascio temporaneo e il test verifica dati e backup. Una destinazione di backup inaccessibile impedisce la migrazione fino al ripristino della destinazione.

Lo script dei permessi ha superato la sola analisi sintattica PowerShell. Nessuna esecuzione o modifica di ACL, gruppi e impostazioni Windows. Collaudo con account standard in macchina virtuale rinviato alla Fase 11.

Il collaudo WPF del 20 dicembre ha usato una radice temporanea per database, backup e log. Il precedente errore 14 in ProgramData rimane di origine incerta. Nessuna prova sul database originale.

## Fase 4 — ingredienti, fornitori, acquisti e prezzi

Implementata:

- Anagrafica ingredienti con categoria, descrizione, unità e nutrienti opzionali, ricerca, modifica e archiviazione reversibile.
- Anagrafica fornitori con recapiti e archiviazione reversibile.
- Inserimento manuale di `Purchase` e `PurchaseItem`, con data, fornitore, quantità/confezione, unità, prezzo, documento di riferimento e note.
- Ogni acquisto e ogni riga sono conservati anche quando il prezzo è identico a quello precedente. Le righe di acquisto mantengono snapshot descrittivi e costituiscono la fonte dello storico; non è stata introdotta una tabella prezzi duplicata.
- Consultazione e ricerca dello storico, confronto tra fornitori e variazioni rispetto al precedente prezzo registrato.
- Conversioni automatiche solo tra unità della stessa famiglia: mg/g/kg, ml/l e unità/pezzi. Massa e volume non vengono convertiti senza una densità dell'ingrediente.
- Migration `20261207184110_Phase4Inventory`, configurazioni EF e vincoli relazionali.

I servizi applicativi e gli store SQLite sono coperti dai test d'integrazione. Il collaudo WPF ha incluso quattro acquisti con cinque righe complessive e ricerca per riferimento.

## Fase 5 — ricette, unità e food cost

Implementata:

- Ricette con porzioni e versioni datate; le versioni precedenti non vengono sovrascritte.
- Righe ingredienti con quantità/unità e snapshot del nome e dei dati nutrizionali disponibili al momento della versione.
- Calcolo deterministico in C# di costo totale e per porzione, food cost, margine lordo sugli ingredienti, prezzo suggerito e nutrienti quando i dati necessari sono disponibili.
- Il costo storico usa l'ultimo acquisto alla data richiesta e non usa prezzi futuri. Se manca un prezzo disponibile, il costo viene indicato come non determinabile.
- Migration `20261207184959_Phase5RecipesFoodCost`.

Le regole economiche sono coperte dai test unitari; persistenza, versionamento, prezzi storici e comportamenti senza prezzo sono coperti dai test SQLite d'integrazione.

## Collaudo grafico del 20 dicembre 2026

Tre avvii di WPF sullo stesso archivio isolato. Al primo salvataggio l'app si è chiusa dopo aver scritto l'ingrediente. La griglia tentava di scrivere nella proprietà di sola lettura `IsArchived`. Corretto il binding per ingredienti e fornitori, la riapertura ha mostrato il dato salvato. Entrambe le sessioni successive si sono chiuse regolarmente.

- Verificati ricerca, modifica, archiviazione e ripristino delle anagrafiche, disponibilità nelle altre schede senza riavvio, rimozione di righe in preparazione e conservazione dello storico. Due acquisti a 2,50 €/kg e uno a 3,00 €/kg da un altro fornitore hanno mostrato variazioni dello 0% e del +20%.
- Verificati rifiuto di fornitore e acquisto vuoti, obiettivo zero e input numerici errati. Prima della correzione, scrivendo `abc` il calcolo riutilizzava l'ultimo obiettivo valido. Ora il risultato viene rimosso e occorre correggere il campo. Per il prezzo sono stati provati `2.50` (rifiutato) e `2,50` (accettato).
- Verificati archiviazione e ripristino della ricetta, versioni e ricalcolo retroattivo. Per 400 g di farina, prezzo di vendita di 5 € a porzione e obiettivo del 25%, i risultati osservati sono stati i seguenti.

| Data richiesta | Porzioni | Totale | A porzione | Food cost | Margine ingredienti a porzione | Prezzo suggerito |
|---|---:|---:|---:|---:|---:|---:|
| 17/12, prima degli acquisti | 2 | Indeterminabile | — | — | — | — |
| 19/12, anche dopo la nuova versione | 2 | 1,00 € | 0,50 € | 10% | 4,50 € | 2,00 € |
| 20/12, prima della nuova versione | 2 | 1,20 € | 0,60 € | 12% | 4,40 € | 2,40 € |
| 20/12, seconda versione | 4 | 1,20 € | 0,30 € | 6% | 4,70 € | 1,20 € |

Le calorie per porzione sono passate da 700 a 350. Una seconda ricetta con 0,4 kg ha confermato il totale di 1,20 €. Aggiungendo 5 g di sale senza acquisti il costo è diventato indeterminabile. Dopo un acquisto di sale a 2 €/kg il totale è salito a 1,21 €.

Corrette anche la sovrapposizione dei pannelli, le selezioni dopo il salvataggio e la visualizzazione di valori assenti. L'ultima sessione non ha ripetuto gli avvisi EF sulle collezioni delle ricette. Dopo la chiusura sono stati rifiniti i messaggi di cambio scheda e rimozione riga e il singolare di porzione. Questi ultimi ritocchi sono stati compilati e sottoposti alla suite automatica, senza ulteriore passaggio grafico.

## Fase 6 — menu e marginalità

La scheda **Menu e marginalità** consente di gestire piatti, prezzi, archiviazione reversibile e simulazioni. Il confronto tiene fissi il prezzo del piatto e la versione della ricetta alla data di analisi. La simulazione è temporanea e può sostituire una riga e cambiare il prezzo nella stessa prova.

La suite comprende cinque nuovi test. Coprono validazione, arrotondamento, margine negativo, ingredienti ripetuti, unità incompatibili, riapertura, aggiornamenti obsoleti, versioni, prezzi futuri o assenti e isolamento delle simulazioni. Un test migra un archivio della Fase 5 con una ricetta e controlla che la copia preventiva contenga la ricetta e preceda la creazione di `MenuDishes`. Due inizializzazioni consecutive preservano la ricetta e producono un solo backup preventivo.

Prova WPF automatizzata con uno strumento temporaneo esterno alla suite. Avvio della finestra reale, compilazione dei controlli, esecuzione dei comandi e controllo visivo della schermata anche a 1050 × 700. Procedura ripetibile con dati sintetici su archivio isolato:

1. Registrare farina a 2 €/kg prima della data di confronto, poi a 3 €/kg alla data di analisi. Registrare semola a 1 €/kg alla data di analisi.
2. Creare una ricetta con 400 g di farina per due porzioni e salvare un piatto a 5 €. Verificare che il costo passi da 0,40 a 0,60 € e il food cost dall'8% al 12%.
3. Sostituire la farina con semola e provare 4 €. Risultato osservato per porzione di 0,20 € di costo, 5% di food cost, 3,80 € di margine e variazione di −0,60 €. Il listino resta a 5 €.
4. Verificare il rifiuto di un prezzo non numerico, azzerare la prova, salvare esplicitamente 6 €, archiviare e ripristinare il piatto. Il prezzo rimane 6 €.

## Fase 7 — verifica del 23 dicembre 2026

Fase consolidata con modello OCR italiano e collaudo documentale ripetibile. La build della solution non produce avvisi. Sono passati 61 test xUnit, inclusi i controlli su conferma, numeri italiani, IVA, duplicati, acquisti di fornitori diversi e ripristino degli allegati. EF non rileva differenze tra modello e snapshot.

Il test separato `dotnet run --file tests/InvoiceReading.cs` genera e legge PDF testuale, PDF con OCR forzato, JPEG, PNG, scansione PDF e PDF misto. Verificati anche formato errato e cancellazione prima della lettura. Il documento sintetico contiene una riga di farina da 2 kg a 5 €/kg e un totale di 11 € con 1 € di IVA. I risultati non misurano l'accuratezza su documenti reali.

Prova WPF con strumento temporaneo esterno alla suite, profilo isolato e dati sintetici. Verificati caricamento della schermata, importazione tramite ViewModel, correzione del numero prima del salvataggio, salvataggio manuale senza allegato, ricerca e copia del PDF identica byte per byte. I dialoghi nativi e la conferma tramite mouse non sono stati automatizzati. La compilazione dello strumento esterno ha prodotto avvisi CS1701 sui riferimenti al runtime di CommunityToolkit. Entrambe le prove WPF sono terminate correttamente.

Da collaudare fatture anonimizzate di fornitori diversi, impaginazioni complesse, scansioni inclinate, interruzione durante OCR, dipendenze native su macchina pulita e crescita dei backup. Il modello italiano è incluso nel repository. Nessuna prova sulla cartella ProgramData.

## Fase 7.1 — verifica del 24 dicembre 2026

Nessuna nuova migrazione. Sette casi xUnit aggiunti coprono abbinamenti, confezioni, unità, importi, conferma dalla bozza e dall'archivio, aggiornamento del food cost dalla data di acquisto, concorrenza e mancato salvataggio parziale. Un trigger di prova forza un errore sul collegamento e il test controlla che non rimangano né fattura né acquisto né righe. Due richieste concorrenti sullo stesso documento hanno prodotto un solo acquisto.

Collaudo automatizzato della finestra WPF con uno strumento temporaneo esterno e archivi isolati. La fattura 123 è stata importata dalla bozza dopo aver provato annullamento e prezzo non numerico. La 124 è stata importata dall'archivio. Nello storico sono rimasti entrambi gli acquisti a 5 €/kg. Per la 125 scansionata la bozza è stata modificata per simulare due confezioni da 500 g a 5 € l'una e una riga di trasporto esclusa. Verificati blocco per contenuto mancante, segnalazione della differenza e prezzo di 10 €/kg. Il compilatore dello strumento esterno ha segnalato CS1701 sui riferimenti a CommunityToolkit, assente nella build della solution.

Due problemi riprodotti durante le prove:

- SQLite 5 intermittente durante i backup in parallelo. La pulizia delle connessioni di test e ripristino è stata limitata al pool dell'archivio interessato. Quattro esecuzioni consecutive della suite di integrazione sono riuscite dopo la correzione, seguite dalle verifiche finali con il nuovo caso di concorrenza.
- Errore nativo 0xC0000005 all'uscita dal processo WPF dopo la rasterizzazione di un PDF. La causa interna al componente nativo non è accertata. La lettura PDF ora avviene in un processo locale separato. Due collaudi completi consecutivi con i tre facsimili sono terminati con codice 0. Per verificare anche questo percorso dopo la build su Windows eseguire `dotnet run --file tests/InvoiceReading.cs -- src/RistoManager.UI/bin/Debug/net10.0-windows10.0.19041.0/RistoManager.UI.exe`.

## Decisioni tecniche mantenute

- `Core` contiene dominio, unità e calcoli; `Application` orchestra i casi d'uso; `Infrastructure` implementa store EF/SQLite; WPF usa ViewModel e servizi applicativi.
- I `DbContext` vengono creati per operazione tramite factory; nessun contesto globale resta aperto per tutta la vita dell'app.
- SQLite conserva i `decimal` come testo, senza conversioni monetarie persistenti a `double`. I calcoli vengono eseguiti in C# con scala e arrotondamenti espliciti.
- EF Core SQLite non traduce ordinamenti di `DateTimeOffset` in SQL: lo store filtra i record candidati e ordina in C# dopo la materializzazione.
- I prezzi acquistati sono registrazioni immutabili dello storico; i costi della ricetta non si basano su un prezzo corrente sovrascritto.

## Fase 8 — verifica del 24 dicembre 2026

- Test SQLite temporanei sulla migrazione da Fase 7, copia preventiva, conservazione fatture, doppia inizializzazione, concorrenza, residuo tra periodi diversi, duplicati e importazione successiva a una spesa.
- Test di precisione, annullamento, prezzi mancanti o a zero, unità, esclusione dei prezzi futuri, categorie, margini e CSV. Verifiche PDF e OCR ripetute con esito positivo.
- Collaudo WPF automatizzato su database temporaneo con dati sintetici. Avvio, salvataggio tramite pulsante, modifica e filtro, sei schede del report, esportazione e annullamento tramite ViewModel. Quattro acquisti per 460 € e cinque spese per 1.014,50 € hanno prodotto 1.474,50 €. Dopo l’annullamento di 14,50 € le spese attive erano 1.000 €. Dialoghi di conferma e selezione file non collaudati manualmente. Avvisi CS1701 solo nella compilazione del programma di prova esterno.
- Il confronto menu usa il prezzo di vendita corrente. Le spese senza fattura richiedono verifica manuale contro eventuali duplicati. Nessuna prova su dati reali o ACL.

## Fase 9 — verifica del 24 dicembre 2026

- Tre test SQLite aggiuntivi su proiezioni senza note, variazioni, confronti per fornitore, prezzi futuri esclusi, menu, input, limiti e cancellazione. Nessuna nuova migration o dipendenza.
- `dotnet run --file tests/LocalAssistant.cs` verifica separatamente il client HTTP con risposte simulate, incluse esclusione cloud, errori, concorrenza, limiti, cancellazione e ripresa.
- WPF automatizzato su database temporaneo. A servizio spento, riepilogo disponibile, messaggio di indisponibilità e dashboard funzionante. Con Ollama 0.34.0 e llama3:latest già installato, il modello ha riportato correttamente 2,40 €/kg e +14,29% per la farina sintetica. Server di prova avviato solo temporaneamente con cloud disabilitato. Nessun download di modelli, provisioning o accesso a ProgramData.
- Il primo tentativo diretto di generazione ha restituito HTTP 500. Causa non accertata. Successivi test con richiesta minima e WPF riusciti. Avvisi CS1701 solo nello strumento esterno di automazione WPF. Restano da misurare prestazioni su PC meno potenti e qualità delle risposte su altri modelli. Le risposte sono suggerimenti da verificare.

## Fase 10 — verifica del 24 dicembre 2026

- Controllo NuGet con `dotnet list RistoManager.slnx package --vulnerable --include-transitive --no-restore`. Nessuna vulnerabilità nota segnalata nelle dipendenze degli otto progetti alla data del controllo. Non costituisce una certificazione.
- Nuovi test su compatibilità dello schema, migrazioni interrotte nella cronologia, rotazione, ripristino della copia più vecchia, file personali, sessioni simultanee e cataloghi con 2 e 101 prodotti più un ingrediente storico della ricetta. Nessuna migration aggiunta. Ripetuti i controlli OCR, client Ollama simulato e corrispondenza modello EF.
- WPF automatizzato con SQLite isolato a 1050 × 700. Provati spostamento del focus tra le date, caricamento storico, errore per copia inesistente, navigazione bloccata e ripristino via ViewModel con totale di 1.460 €. I dialoghi nativi e la chiusura dopo conferma non sono stati pilotati. CS1701 solo nel programma di prova esterno.
- `dotnet run -c Release --file tests/Resilience.cs` genera 1.000 acquisti da 20 righe. Dopo il riscaldamento, mediana di cinque letture sul PC di sviluppo, in millisecondi.

| Operazione | Prima | Dopo |
| --- | ---: | ---: |
| Report di 30 giorni | 84,0 | 6,9 |
| Storico completo di 20.000 righe | 191,5 | 159,9 |
| Prezzi alla data per 20 ingredienti | 188,7 | 1,8 |

I tempi riguardano servizi e persistenza. Il confronto dei prezzi della ricetta è stato misurato subito prima di ottimizzare quel metodo. Allocazioni medie per lettura da 17,14 a 0,26 MB per i prezzi, da 27,10 a 25,90 MB per lo storico e da 1,23 a 1,38 MB per il report. Sono misure locali indicative, non obiettivi garantiti.

Il test verifica anche 4 operatori con 25 inserimenti ciascuno e 8 letture concorrenti. Un processo figlio viene interrotto dopo una scrittura confermata e una seconda non confermata. Alla riapertura è presente solo la prima, integrity_check restituisce ok e il ripristino riporta il totale sintetico da 1.600 a 1.500 €. Non si simula la perdita di alimentazione fisica.

## Fase 11 — verifica del 24 dicembre 2026

- Build e test Release superati. `scripts/Build-Distribution.ps1 -Version 0.11.0` ha prodotto RistoManager-0.11.0-win-x64-Setup.exe (98.459.648 byte). SHA-256 della build di prova `52A06F31EE490E0BC261D66F446F6403536A1DFAF8F1D1BE785123C14C96C738`. Il PackageCode cambia ad ogni ricompilazione. Nessuna firma del prodotto. Redistributable Microsoft 14.52.37025.0 verificato mediante Authenticode e hash.
- Ispezionati setup, risorse, tabelle MSI e 471 file del cabinet. Le azioni di costing hanno risolto Program Files e il menu Start comune. Verificati riconoscimento account e rifiuto del gruppo Users con programma separato di sola lettura. Lo script dei permessi è stato analizzato sintatticamente senza eseguirlo.
- Due avvii del programma pubblicato con conferma del CoreCLR locale, del database temporaneo riaperto e dei log isolati. Test PDF e OCR, inclusi PDF misti e scansioni, e client Ollama simulato superati.
- Nessuna installazione sul PC di sviluppo. Ambiente Windows pulito isolato non disponibile. Restano da verificare UAC, ACL, installazione del runtime, aggiornamento, rollback, disinstallazione e riapertura dopo reinstallazione. Vedere [guida tecnica](DISTRIBUZIONE.md) e [guida utente](INSTALLAZIONE.md).

## Problemi aperti, ordinati per gravità

1. **Prima dell'uso con dati reali:** l'avvio sul percorso predefinito ha avuto un errore SQLite 14 e non è stato ripetuto sul database locale. La causa non è stata determinata; non va dichiarato verificato il funzionamento su ProgramData.
2. **Prima dell'uso condiviso o distribuzione:** i permessi osservati in precedenza su `C:\ProgramData\RistoManager\Data` includono `BUILTIN\Users: Write` e non mostrano il gruppo approvato `RistoManagerDataUsers`. Questo non rispetta la policy ACL documentata e può consentire modifiche al database a utenti Windows non autorizzati. Non ho cambiato ACL: il provisioning va applicato dall'installer elevato tramite `scripts/Set-RistoManagerDataAccess.ps1` e verificato con account autorizzati.
3. La migration del modello gestionale sul database ProgramData e la relativa copia preventiva non sono state eseguite in questa sessione.
4. Restano da provare account standard, contesa di lunga durata, spazio disco esaurito, arresto durante una migrazione o un ripristino e accessibilità con lettore di schermo.
5. Prima della distribuzione servono la prova completa in VM, la verifica dei diritti di ridistribuzione e una build firmata.

## Prossimo passo

La Fase 7.1 è stata collaudata con documenti sintetici e database isolati. Prima di usare un database reale va pianificata una verifica controllata del percorso ProgramData e della policy ACL, proteggendo i dati presenti. Convalidare la Fase 11 in ambiente separato prima di autorizzare il rilascio.
