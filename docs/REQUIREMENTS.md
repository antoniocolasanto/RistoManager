# Requisiti di RistoManager

## Obiettivo e utenti

RistoManager è un'applicazione desktop Windows professionale per ristoratori. Deve aiutare a capire il costo di produzione dei piatti, le variazioni dei prezzi degli ingredienti e le leve economiche che incidono sulla redditività. Le sezioni seguenti definiscono i requisiti permanenti; lo stato effettivo di implementazione e verifica è riportato in `docs/PROJECT_STATUS.md` e nella roadmap. La presenza di codice da sola non equivale a verifica.

## Vincoli di prodotto

- **Offline-first e local-first:** le funzioni gestionali fondamentali funzionano senza Internet e i dati restano sul computer del ristorante. Non sono ammessi backend, cloud o API a pagamento obbligatori.
- **AI facoltativa:** Ollama può mancare, non rispondere o fallire senza compromettere il gestionale.
- **Calcoli affidabili:** i calcoli economici e le conversioni sono deterministici e realizzati in C# con `decimal`; precisione e arrotondamenti sono espliciti. L'AI non calcola food cost, conversioni, margini o prezzi e non aggiorna autonomamente il database.
- **Uso quotidiano:** protezione da perdita e corruzione dei dati, gestione dei guasti, prestazioni adeguate, backup, aggiornamenti che preservano i dati e interfaccia accessibile a persone non tecniche.
- **Tecnologie da preservare:** C#, .NET 10, WPF, MVVM, CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting e DI, EF Core, SQLite, Serilog, xUnit, Git/GitHub; Ollama solo per l'AI locale opzionale. Ogni sostituzione richiede una motivazione tecnica documentata e approvazione.

## Stato al 24 dicembre 2026

Le fasi fino alla Fase 10 sono consolidate. Build senza avvisi e 89 test superati (28 unitari e 61 d'integrazione con SQLite temporaneo isolato). La verifica runtime WPF aggiornata è riportata in `docs/PROJECT_STATUS.md`. Sono implementati i requisiti gestionali di ingredienti, fornitori, acquisti/storico prezzi, unità, versioni ricetta, food cost, menu, simulazioni, fatture, OCR locale, spese, dashboard e report CSV. È disponibile l’assistente Ollama opzionale. La distribuzione è implementata come pacchetto di prova Windows x64, in attesa di convalida in VM e firma.

## Funzioni richieste

### Ingredienti

Anagrafica con nome, categoria, descrizione, unità di misura, informazioni nutrizionali e calorie opzionali, oltre a dati utili alla gestione. Supporta ricerca, filtri, modifica e archiviazione. Archiviare un ingrediente non deve cancellare i riferimenti presenti in acquisti o ricette storiche.

### Fornitori

Gestione di anagrafiche e recapiti, associazione degli acquisti e confronto dei prezzi degli ingredienti tra fornitori.

### Acquisti e storico prezzi

Gli acquisti sono rappresentati da `Purchase` e `PurchaseItem`. Ogni acquisto conserva data, fornitore, prodotti, quantità, unità, prezzi e gli altri dati economici necessari. L'inserimento manuale completo è sempre disponibile.

Ogni acquisto viene registrato integralmente, anche quando il prezzo non è cambiato. Non accorpare, sovrascrivere o cancellare righe per rendere unico un prezzo. `PurchaseItem` è la fonte primaria dello storico; non aggiungere una tabella parallela `IngredientPriceHistory` senza una necessità tecnica dimostrata. L'utente può consultare acquisti precedenti, confrontare prezzi nel tempo e tra fornitori, individuare rincari e variazioni percentuali e chiedere quale prezzo fosse disponibile a una data.

### Unità e confezioni

Supporto minimo: mg, g, kg, ml, l, unità e pezzi. Converti automaticamente solo unità della stessa famiglia. Non convertire massa e volume senza densità specifica dell'ingrediente. Rappresenta correttamente confezioni, quantità acquistate e costo per unità di misura.

### Ricette, food cost e nutrizione

Le ricette contengono ingredienti e quantità e gestiscono numero di porzioni, costo complessivo e costo per porzione. Se disponibili i dati nutrizionali, calcola i valori della ricetta.

Il motore deterministico e indipendente da UI e AI calcola costo ingredienti, costo totale e per porzione, percentuale di food cost, prezzo di vendita, margine lordo riferito al solo costo ingredienti e prezzo suggerito per un obiettivo di food cost. Il margine sugli ingredienti non va chiamato utile effettivo del ristorante.

Per un costo storico usa l'ultimo prezzo di acquisto disponibile alla data richiesta. Non esiste un costo determinabile se non esiste un acquisto precedente o coincidente; non usare acquisti futuri. Predisponi la selezione di metodologie alternative (per esempio costo medio ponderato) senza complicare inutilmente la prima implementazione. Valuta la conservazione delle versioni delle ricette per le analisi storiche.

### Menu e simulazioni

Gestione dei piatti del menu e dei prezzi di vendita, con visualizzazione di costo, food cost, margine e impatto delle variazioni dei prezzi degli ingredienti. Le simulazioni, come sostituire un ingrediente o cambiare il prezzo, non modificano da sole le ricette definitive.

### Fatture, documenti e OCR

`Invoice` è un concetto distinto da `Purchase`; fatture, fornitori e acquisti possono essere associati senza confonderne il ruolo né duplicare gli importi. Importa PDF e immagini e conserva i documenti consultabili nel tempo.

L'OCR è locale e indipendente da Ollama. Flusso: PDF/immagine → estrazione testo o OCR → parsing deterministico → dati strutturati → revisione e correzione manuale → conferma → salvataggio. Se il PDF contiene testo utilizzabile, estrailo direttamente. Estrai quando possibile fornitore, numero e data fattura, descrizioni, quantità, unità, prezzi, importi e dati fiscali. Non creare ingredienti definitivi né modificare dati esistenti senza conferma. L'inserimento manuale rimane disponibile.

### Importazione assistita degli acquisti

Permettere di trasformare righe verificate in un acquisto solo dopo conferma esplicita. Mostrare e consentire di verificare data, ingrediente, numero di confezioni, contenuto, unità e prezzo netto. Le righe escluse restano in fattura. Non creare ingredienti automaticamente e non duplicare i movimenti già collegati. Conservare il percorso di sola archiviazione.

### Spese, dashboard e report

Registra spese per categoria e periodo evitando doppi conteggi con fatture, acquisti e spese collegate. La dashboard presenta solo indicatori supportati dai dati registrati: andamento acquisti e prezzi, rincari, confronto fornitori, food cost e margini dei piatti, spese e indicatori economici calcolabili. Offre filtri temporali ed esportazione dei report.

### Assistente AI locale

L'utente può porre domande in linguaggio naturale su rincari, food cost, convenienza dei fornitori, possibili sostituzioni e andamento delle spese. Flusso obbligatorio: utente → Application → recupero controllato dei dati e calcoli deterministici → contesto strutturato → servizio AI → Ollama → risposta. L'AI non accede liberamente al database e non modifica i dati. Gestisci timeout, cancellazione, errori e risorse limitate; non bloccare il thread UI.

### Backup e ripristino

Prima dell'uso con dati reali sono obbligatori backup manuali e automatici, verifica di integrità, ripristino controllato, error handling, rotazione di più copie e destinazione su supporti esterni. Crea un backup prima delle migrazioni rischiose. Il procedimento deve essere compatibile con SQLite/WAL: non copiare il solo file del database aperto ignorando i file WAL.

## Requisiti tecnici e non funzionali

### Architettura

Clean Architecture pragmatica, senza dipendenze inutili. `Core`: dominio, value object, regole e calcoli. `Application`: casi d'uso, contratti, DTO e orchestrazione. `Infrastructure`: EF Core/SQLite, filesystem, backup e adattatori tecnici. `UI`: WPF, MVVM, navigazione, presentazione e composition root. `AI` e `Documents`: componenti isolati con dipendenze verso Application/Core.

Dipendenze consentite: Application → Core; Infrastructure → Application + Core; AI → Application + Core; Documents → Application + Core; UI → Application + Infrastructure + AI + Documents; UnitTests → Application + Core; IntegrationTests → Infrastructure + Application + Core. Core non dipende da WPF, EF Core, SQLite, Serilog, Ollama o filesystem concreti. View e ViewModel non accedono al database.

### Persistenza

SQLite tramite EF Core. Database previsto in `C:\ProgramData\RistoManager\Data\ristomanager.db`; log in `C:\ProgramData\RistoManager\Logs`. La policy approvata assegna l'accesso tramite il gruppo Windows locale `RistoManagerDataUsers`: l'installer dovrà creare/verificare il gruppo, aggiungervi gli account autorizzati e concedere `Modify` soltanto alle directory `Data` e `Logs`, senza scrittura al gruppo integrato `Users`. L'applicazione non deve elevare i privilegi né cambiare ACL a ogni avvio; deve segnalare chiaramente errori di accesso. Configura foreign keys, WAL, busy timeout, transazioni, indici, migrations, vincoli e concorrenza. Definisci e documenta le impostazioni di durabilità. Non usare `EnsureCreated` insieme alle migrations. In WPF usa `DbContext` di breve durata, non un contesto globale.

I test usano database temporanei isolati, mai il database reale.

### Interfaccia

WPF con MVVM, componenti riutilizzabili, lingua iniziale italiana e struttura compatibile con localizzazione futura. Navigazione prevista: Dashboard, Ingredienti, Fornitori, Acquisti, Fatture, Ricette, Menu e food cost, Spese, Report, Assistente AI, Impostazioni. Fornisci validazione, messaggi comprensibili, stati di caricamento, conferme per azioni distruttive e operazioni asincrone che non bloccano la UI.

### Distribuzione

Installer Windows semplice, pubblicazione self-contained e valutazione di Inno Setup o WiX. L'utente non deve installare IDE, SDK, server database o strumenti di sviluppo. L'installer assegna permessi applicativi appropriati; gli aggiornamenti preservano i dati; la disinstallazione non cancella i dati del ristorante. Ollama resta opzionale.

## Criterio di conformità

Una funzione è “implementata” solo quando il codice esiste e svolge il flusso richiesto; è “verificata” solo quando una prova riproducibile lo dimostra. Una dipendenza NuGet installata, una classe vuota o una schermata dimostrativa non completano un requisito.
