# Stato del progetto

## Verifica corrente

- **Data:** 20 dicembre 2026 (Europe/Warsaw).
- **Repository:** branch `main`, commit di base `c1b8886` (`Implement phase 3 backup and restore`).
- **Ambito del consolidamento** — Fasi 4 e 5, correzioni emerse dal collaudo e documentazione.
- **Build:** tutti gli 8 progetti della solution compilano con 0 avvisi e 0 errori.
- **Test:** 33 test d'integrazione con SQLite reale e 14 test unitari superati.
- **WPF:** avvio visibile verificato con database SQLite temporaneo isolato; le schede delle Fasi 4 e 5 vengono caricate. Inserimenti, modifiche, archiviazioni e calcoli sono stati provati con dati sintetici senza accedere al database ProgramData.
- **Migrations:** sono presenti la migration baseline e due nuove migrations; `has-pending-model-changes` ha riportato che il modello EF corrisponde allo snapshot.

La Fase 1 è consolidata nel commit `b8492ad`; la Fase 2 nel commit `a9243a5`; la Fase 3 nel commit `c1b8886`. Le Fasi 4 e 5 risultano implementate, verificate e consolidate insieme.

## Risultati delle verifiche

Il 20 dicembre la build degli 8 progetti e la suite sono riuscite con SDK 10.0.405. I comandi usano il profilo CLI temporaneo e il ripristino dei pacchetti già disponibile.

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
5. Il prodotto non include ancora menu e simulazioni (Fase 6), fatture/documenti/OCR, spese/report, assistente AI o installer e aggiornamenti.

## Prossimo passo

Le Fasi 4 e 5 sono implementate e i controlli automatizzati richiesti sono riusciti. Prima di usare un database reale va pianificata una verifica controllata del percorso ProgramData e della policy ACL, proteggendo i dati presenti. La Fase 6 non è stata avviata.
