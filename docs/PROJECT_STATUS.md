# Stato del progetto

## Verifica corrente

- **Data:** 23 dicembre 2026 (Europe/Warsaw).
- **Repository:** branch `main`, commit di base `b48feb0` (Fase 6).
- **Fase 6** — Menu, marginalità e simulazioni consolidati dopo il collaudo con SQLite temporaneo.
- **Build:** tutti gli 8 progetti della solution compilano con 0 avvisi e 0 errori.
- **Test:** 38 test d'integrazione con SQLite reale e 23 test unitari superati.
- **WPF:** avvio visibile verificato con database SQLite temporaneo isolato; le schede delle Fasi 4, 5 e 6 vengono caricate. Inserimenti, modifiche, archiviazioni e calcoli sono stati provati con dati sintetici senza accedere al database ProgramData.
- **Migrations:** sono presenti la migration baseline e le quattro migrations delle Fasi 4–7; `has-pending-model-changes` ha riportato che il modello EF corrisponde allo snapshot.

La Fase 1 è consolidata nel commit `b8492ad`; la Fase 2 nel commit `a9243a5`; la Fase 3 nel commit `c1b8886`. Le Fasi 4 e 5 risultano implementate, verificate e consolidate insieme.

## Risultati delle verifiche

Il 23 dicembre la build degli 8 progetti e la suite sono riuscite con SDK 10.0.405. I comandi usano il profilo CLI temporaneo e il ripristino dei pacchetti già disponibile.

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

## Decisioni tecniche mantenute

- `Core` contiene dominio, unità e calcoli; `Application` orchestra i casi d'uso; `Infrastructure` implementa store EF/SQLite; WPF usa ViewModel e servizi applicativi.
- I `DbContext` vengono creati per operazione tramite factory; nessun contesto globale resta aperto per tutta la vita dell'app.
- SQLite conserva i `decimal` come testo, senza conversioni monetarie persistenti a `double`. I calcoli vengono eseguiti in C# con scala e arrotondamenti espliciti.
- EF Core SQLite non traduce ordinamenti di `DateTimeOffset` in SQL: lo store filtra i record candidati e ordina in C# dopo la materializzazione.
- I prezzi acquistati sono registrazioni immutabili dello storico; i costi della ricetta non si basano su un prezzo corrente sovrascritto.

## Problemi aperti, ordinati per gravità

1. **Prima dell'uso con dati reali:** l'avvio sul percorso predefinito ha avuto un errore SQLite 14 e non è stato ripetuto sul database locale. La causa non è stata determinata; non va dichiarato verificato il funzionamento su ProgramData.
2. **Prima dell'uso condiviso o distribuzione:** i permessi osservati in precedenza su `C:\ProgramData\RistoManager\Data` includono `BUILTIN\Users: Write` e non mostrano il gruppo approvato `RistoManagerDataUsers`. Questo non rispetta la policy ACL documentata e può consentire modifiche al database a utenti Windows non autorizzati. Non ho cambiato ACL: il provisioning va applicato dall'installer elevato tramite `scripts/Set-RistoManagerDataAccess.ps1` e verificato con account autorizzati.
3. La migration del modello gestionale sul database ProgramData e la relativa copia preventiva non sono state eseguite in questa sessione.
4. Le nuove funzioni non sono ancora state provate con un account Windows standard, sotto concorrenza prolungata o con un arresto forzato durante scritture.
5. Il prodotto non include ancora spese/report, assistente AI o installer e aggiornamenti.

## Prossimo passo

La Fase 7 è stata collaudata con documenti sintetici e database isolati. Prima di usare un database reale va pianificata una verifica controllata del percorso ProgramData e della policy ACL, proteggendo i dati presenti. La Fase 8 resta pianificata.
