# RistoManager

Gestionale desktop Windows offline-first per ristoranti, sviluppato in C#/.NET 10 e WPF. Registra ingredienti, fornitori e acquisti; conserva lo storico dei prezzi e calcola in modo deterministico costi e food cost delle ricette.

## Stato verificato

Le Fasi 1–3 sono consolidate nei commit `b8492ad`, `a9243a5` e `c1b8886`. Le Fasi 4 e 5 sono consolidate in `c3fe640`. La Fase 6 è consolidata in `b48feb0`. La Fase 7 aggiunge fatture e OCR locale. La Fase 7.1 permette di creare un acquisto dalle righe verificate. Le anagrafiche, acquisti e storico prezzi, versioni delle ricette, unità e food cost sono collegati a SQLite e alla UI WPF. La build completa è riuscita senza avvisi; tutti gli 89 test (28 unitari, 61 d'integrazione) sono superati. Il collaudo grafico su SQLite temporaneo ha verificato salvataggi, riapertura, storico prezzi e calcoli su dati di prova. L'avvio sul percorso ProgramData resta da verificare: una prova precedente ha restituito SQLite Error 14.

La Fase 10 è consolidata in `d96e52d`. Per la Fase 11 è stato generato un installer di prova Windows x64 0.11.0 con pubblicazione self-contained. Prima della distribuzione commerciale servono firma, verifica delle licenze e collaudo su macchina pulita, inclusi ProgramData e ACL.

- [Guida di installazione](docs/INSTALLAZIONE.md)
- [Build, firma, aggiornamento e prove in VM](docs/DISTRIBUZIONE.md)

## Funzioni presenti

- Ingredienti con categoria, descrizione, unità e nutrienti opzionali; ricerca, modifica e archiviazione reversibile.
- Fornitori e recapiti; archiviazione senza perdere gli acquisti pregressi.
- Inserimento manuale di acquisti e righe; ogni riga resta nello storico anche se il prezzo coincide con uno precedente.
- Consultazione dello storico e confronto per fornitore; variazione percentuale rispetto all'acquisto precedente.
- Ricette versionate con data di efficacia, porzioni, ingredienti e snapshot dei nomi e dei dati nutrizionali.
- Costo totale e per porzione, food cost, margine lordo sugli ingredienti e prezzo suggerito per food cost obiettivo.
- Prezzi storici “alla data”: usa l'acquisto più recente non successivo alla data e segnala i prezzi mancanti; non usa acquisti futuri.
- Menu e marginalità per porzione. Salva il piatto collegandolo a una ricetta e indica il prezzo di vendita. Confronta i costi di acquisto a due date o prova un altro prezzo e una sostituzione senza salvare lo scenario.
- Backup locali manuali e automatici, verifica e ripristino controllato.

### Fase 8 · Spese e report

Apri **Spese**, indica data, categoria, descrizione e importo in euro con la virgola. Puoi usare una categoria esistente o scriverne una. Collega la fattura se disponibile. Registra soltanto costi aggiuntivi, ad esempio 10 € di trasporto su un imponibile di 110 € con 100 € di merci già acquistate. **Annulla spesa** conserva la registrazione e la esclude dai calcoli.

In **Dashboard e report** scegli le date e premi **Aggiorna**. Il periodo iniziale va dal primo giorno del mese a oggi. Le schede mostrano riepilogo mensile, categorie, variazioni, confronto per fornitore, menu, acquisti e spese. **Esporta report CSV** salva tutte le sezioni in un nuovo file UTF-8 per Excel. Il trattino indica un dato non determinabile. Il margine riguarda solo gli ingredienti.

### Fase 10 · Uso sicuro dei backup

Salva il lavoro aperto e chiudi le altre istanze prima di ripristinare. Dal pannello **Backup e ripristino** seleziona una copia fidata. RistoManager ne verifica struttura e integrità e salva lo stato corrente. Dopo il successo riapri l’applicazione. La cartella dati deve avere spazio per una copia temporanea del file scelto e per i backup di sicurezza.

Le copie contengono anche gli allegati. Proteggi i supporti esterni e i CSV come il database. I file di coordinamento `.sessions` e `.maintenance` sono gestiti automaticamente nella cartella dati. Non è necessario cancellarli.

Per ripetere la prova di carico da un ambiente di sviluppo esegui `dotnet run -c Release --file tests/Resilience.cs`. Lo strumento genera un database temporaneo da 20.000 righe e interrompe unicamente un proprio processo figlio per verificare il recupero. Dettagli e limiti in [PROJECT_STATUS](docs/PROJECT_STATUS.md).

### Fase 9 · Assistente locale

1. Apri **Assistente AI**, imposta le date (massimo 366 giorni) e seleziona un esempio o scrivi la domanda. Il periodo è quello dei campi data.
2. Premi **Prepara riepilogo**. La colonna centrale mostra i dati calcolati in C# anche senza Ollama. Se hai modificato i movimenti, rigenera il riepilogo.
3. Per la spiegazione avvia Ollama sul PC con un modello GGUF locale già installato. Seleziona **Attiva Ollama per questa sessione**, premi **Cerca modelli** e scegli il modello.
4. Controlla domanda e dati e premi **Chiedi a Ollama**. Puoi premere **Interrompi**. Verifica le risposte e le ipotesi di sostituzione. Il gestionale non scarica modelli né salva la conversazione.

Il client usa solo `127.0.0.1:11434`. Utilizza un servizio locale fidato. Per disabilitare il cloud anche nel server consulta la [guida Ollama](https://docs.ollama.com/faq#how-do-i-disable-ollamas-cloud-features). Evita dati personali nelle domande.

Prova del client con risposte simulate e senza database mediante `dotnet run --file tests/LocalAssistant.cs`. Prova facoltativa con dati sintetici e modello già disponibile mediante `dotnet run --file tests/LocalAssistant.cs -- --local llama3:latest`.

## Fatture e lettura locale

Apri **Fatture → Nuova fattura**. Compila i dati a mano o scegli **Importa PDF o immagine**. Sono supportati PDF fino a 15 pagine, JPEG e PNG fino a 25 megapixel, con un limite di 20 MiB per file. Per i PDF con un livello di testo errato puoi selezionare **Forza OCR sui PDF** e reimportare il file. Verifica prima di sostituire una bozza.

Confronta i dati proposti con il documento originale. Seleziona un fornitore già registrato, verifica numero, data, imponibile, IVA e totale. Usa la virgola per i decimali. Modifica le celle con doppio clic e aggiungi le righe mancanti. Per collegare acquisti già registrati, selezionali e usa **Salva solo fattura**. Questo pulsante non genera movimenti né ingredienti. In **Archivio fatture** cerca per numero o fornitore ed esporta una copia dell'originale con un nuovo nome.

UI e Documents usano il target Windows 10 build 19041. La build include il modello italiano e i binari OCR. Non occorrono Ollama né download all'apertura delle fatture. Per ripetere la prova documentale autonoma su Windows con .NET 10, dalla radice del progetto esegui `dotnet run --file tests/InvoiceReading.cs`. Usa file sintetici temporanei senza aprire il database.

### Creare un acquisto dalla fattura

1. Registra prima il fornitore e gli ingredienti. Per una prova puoi usare Mulino Test e Farina in grammi.
2. Scegli **Crea acquisto…** nella bozza verificata o su una fattura dell'archivio ancora senza collegamenti. Controlla prima lo storico se avevi già inserito la merce a mano.
3. Verifica gli abbinamenti per nome e seleziona gli ingredienti mancanti. Deseleziona trasporto e servizi. Per 2 kg a 5 €/kg inserisci 2 × 1 kg a 5 €. Per due sacchi da 500 g a 5 € ciascuno inserisci 2 × 500 g a 5 €. Il primo acquisto costa 5 €/kg e il secondo 10 €/kg.
4. Verifica la data di acquisto e il totale netto. **Salva fattura e acquisto** salva entrambi dalla bozza. **Conferma acquisto** aggiunge il movimento da una fattura già archiviata. **Annulla** lascia intatti i dati.
5. Controlla il riferimento della fattura nella scheda **Acquisti**. È consentita una sola importazione per fattura. Le righe escluse restano nel documento e non possono essere importate in un secondo passaggio.

## Tecnologie

- C# e .NET 10, WPF, MVVM e CommunityToolkit.Mvvm.
- Microsoft.Extensions.Hosting e Dependency Injection.
- Entity Framework Core con SQLite; migrations versionate.
- Serilog per log locali; xUnit per test unitari e d'integrazione.
- Ollama locale e facoltativo.

## Struttura

```text
src/
  RistoManager.Core/             Dominio, unità e calcoli economici
  RistoManager.Application/      Casi d'uso e contratti applicativi
  RistoManager.Infrastructure/   SQLite, EF Core, migrations e backup
  RistoManager.UI/               WPF, MVVM e composition root
  RistoManager.AI/               Client Ollama locale opzionale
  RistoManager.Documents/        PDF, immagini e OCR italiano offline
tests/
  RistoManager.UnitTests/
  RistoManager.IntegrationTests/
docs/                             Requisiti, architettura, roadmap e stato
```

## Compilazione e test

Serve Windows con .NET 10 SDK e targeting pack WPF. Da PowerShell nella cartella del repository:

```powershell
dotnet tool restore
dotnet restore RistoManager.slnx --ignore-failed-sources --disable-parallel --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false
dotnet build RistoManager.slnx --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
dotnet test RistoManager.slnx --maxcpucount:1 -nodeReuse:false -p:MSBuildEnableWorkloadResolver=false -p:UseSharedCompilation=false
```

Per avviare l'interfaccia:

```powershell
dotnet run --project src/RistoManager.UI/RistoManager.UI.csproj
```

I test d'integrazione creano store temporanei isolati e applicano le migrations reali; non puntano mai al database del ristorante. `dotnet-ef` è fissato nel manifest locale alla versione 10.0.12. I comandi migration usano `RistoManager.Infrastructure` e la design-time factory, che punta a una cartella temporanea:

```powershell
dotnet tool run dotnet-ef migrations list --project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --startup-project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj
dotnet tool run dotnet-ef migrations has-pending-model-changes --project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj --startup-project src/RistoManager.Infrastructure/RistoManager.Infrastructure.csproj
```

## Dati e decisioni economiche

Il database predefinito è `C:\ProgramData\RistoManager\Data\ristomanager.db`; i log si trovano in `C:\ProgramData\RistoManager\Logs` e i backup gestiti in `Data\Backups`. All'avvio vengono applicate le migrations dopo il backup preventivo richiesto in presenza di migrazioni pendenti. SQLite usa foreign keys, WAL, busy timeout configurabile e `synchronous=FULL`.

SQLite/EF Core conserva i `decimal` come `TEXT`, evitando conversioni persistenti a `double`. Il codice non ordina prezzi `decimal` in SQL. EF Core SQLite non supporta l'ordinamento SQL di `DateTimeOffset`: i filtri su ingrediente e data restano nel database, mentre l'ordinamento cronologico delle righe candidate avviene con `DateTimeOffset` in C#. Prezzi e costi sono calcolati in `decimal` senza arrotondamenti intermedi non dichiarati.

Politica monetaria corrente: prezzo di confezione a 4 decimali; totale riga a centesimi; costi di ricetta e porzione a 4 decimali; percentuali a 2 decimali; arrotondamento dei punti medi `AwayFromZero`; prezzo suggerito arrotondato per eccesso al centesimo. `PurchaseItem` è la fonte primaria dello storico; non esiste una tabella prezzo duplicata. Versioni ricetta e snapshot consentono analisi coerenti con i dati noti al momento della versione.

La policy approvata per l'accesso condiviso usa il gruppo Windows locale `RistoManagerDataUsers`; l'installer è predisposto per applicare `Modify` solo a `Data` e `Logs` tramite `scripts/Set-RistoManagerDataAccess.ps1`. Restano da verificare installazione, aggiornamento, permessi effettivi e disinstallazione su Windows pulito.

## Documenti

- [Requisiti](docs/REQUIREMENTS.md)
- [Architettura e decisioni](docs/ARCHITECTURE.md)
- [Roadmap](docs/ROADMAP.md)
- [Stato verificato e prossimi passi](docs/PROJECT_STATUS.md)
- [Istruzioni permanenti di sviluppo](AGENTS.md)
