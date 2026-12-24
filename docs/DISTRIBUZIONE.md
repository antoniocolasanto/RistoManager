# Distribuzione Windows x64

## Scelte di progetto

Il pacchetto di prova 0.11.0 contiene un launcher di installazione in italiano, un MSI per macchina, lo script dei permessi e il redistributable Visual C++ x64. La build usa Windows Installer, makecab e il compilatore .NET Framework di Windows. Questo evita ulteriori strumenti da installare sulla macchina di build. Sono stati considerati [Inno Setup](https://jrsoftware.org/inno-setup/purchase) e [WiX](https://docs.firegiant.com/wix/osmf/). Per l’attuale pacchetto bastano le funzioni native di Windows Installer. La scelta comporta la manutenzione diretta delle tabelle MSI e richiede prove di compatibilità ad ogni rilascio.

Il launcher di installazione usa .NET Framework del sistema operativo. L’applicazione WPF rimane .NET 10 self-contained, multi-file e senza trimming. L’eseguibile serve anche al worker PDF. Il setup richiede elevazione. L’applicazione resta a privilegi normali. Vengono supportati inizialmente gli account Windows locali o di dominio risolvibili come utenti. Non sono stati convalidati account Entra ID, Microsoft o domini offline.

## Build ripetibile

Su Windows x64 con SDK .NET 10, PowerShell 7.4 o successivo e componenti standard Windows Installer, makecab, expand e Framework64. Dalla radice del repository eseguire in PowerShell.

```powershell
dotnet build RistoManager.slnx -c Release
dotnet test RistoManager.slnx -c Release --no-build
New-Item -ItemType Directory -Force -Path artifacts/setup-tools
Invoke-WebRequest https://aka.ms/vs/18/release/vc_redist.x64.exe -OutFile artifacts/setup-tools/vc_redist.x64.exe
./scripts/Build-Distribution.ps1 -Version 0.11.0
```

La build controlla firma Microsoft e SHA-256 della versione 14.52.37025.0. Il collegamento Microsoft è mobile. Se il contenuto cambia, usare la copia verificata conservata dal responsabile dei rilasci oppure valutare il nuovo runtime, verificarne origine, firma e compatibilità e aggiornare i due hash nei controlli di build e verifica. Non disabilitare i controlli. Prima della consegna verificare i [diritti di ridistribuzione Microsoft](https://learn.microsoft.com/cpp/windows/redistributing-visual-cpp-files) e gli avvisi delle dipendenze. La cartella licenses contiene l’inventario generato dai pacchetti e gli avvisi disponibili. Nessuna licenza commerciale è stata acquistata o accettata per conto del titolare.

Il parametro facoltativo `-NoRestore` presuppone un restore già effettuato per win-x64. Ogni build usa una directory distinta sotto `artifacts/distribution`. Lo script mostra il percorso Stage. Conservarne l’MSI per supporto tecnico, ma consegnare solo Setup, il relativo hash e la guida. Non consegnare direttamente l’MSI perché mancherebbero le operazioni preliminari.

Per il rilascio ufficiale specificare `-SigningThumbprint` e `-TimestampServer` usando un certificato di firma codice con chiave privata in CurrentUser/My e il servizio di marcatura temporale autorizzato. Lo script firma l’eseguibile UI, l’MSI e il setup. Non includere chiavi o password nel repository. Pubblicare l’hash attraverso un canale autenticato. Verificare nuovamente il pacchetto firmato.

## Controlli prima della pubblicazione

```powershell
./installer/Test-Distribution.ps1 -Stage $stage -Version 0.11.0
./tests/PublishedApplication.ps1 -Stage $stage
dotnet run --file tests/InvoiceReading.cs -- "$stage/app/RistoManager.UI.exe"
```

Impostare `$stage` al percorso di build. Il primo test legge risorse, tabelle e archivio MSI, verifica le destinazioni con le azioni di costing e confronta gli hash di ogni file. Il secondo avvia due volte il programma con database e log temporanei e controlla la provenienza del runtime effettivamente caricato. Il terzo prova PDF e OCR. Nessuno dei tre installa il prodotto.

## Aggiornamenti e rollback

Mantenere invariato UpgradeCode. Aumentare la versione a tre numeri per ogni nuovo rilascio. Il ProductCode è stabile per versione, i componenti hanno ID stabili per percorso e il PackageCode cambia ad ogni build. La sequenza [RemoveExistingProducts](https://learn.microsoft.com/windows/win32/msi/removeexistingproducts-action) viene eseguita dopo InstallInitialize. Una versione precedente viene bloccata. La stessa versione usa la modalità di riparazione. Conservare la build distribuita, evitando pacchetti differenti pubblicati con la stessa versione.

Il setup verifica l’account prima di modificare il PC e mantiene i membri esistenti. Visual C++ e provisioning avvengono prima della transazione MSI e possono restare configurati anche quando l’installazione fallisce. In quel caso controllare il gruppo, le ACL e gli eventi MsiInstaller prima di riprovare. I dati non fanno parte delle tabelle File e RemoveFile. La migrazione avviene al primo avvio. In caso di errore conservare dati e backup, isolare il problema e verificare una copia su archivio separato. Non aprire un database aggiornato con una versione precedente. Un eventuale ritorno alla versione precedente richiede la corrispondente copia compatibile e l’intervento di un tecnico.

## Collaudo da eseguire in VM prima del rilascio

Utilizzare una VM Windows x64 aggiornata, ripristinabile da snapshot, senza .NET 10, SDK, IDE, Ollama o dati reali. Creare un amministratore e due utenti standard di prova. Lasciare la rete disconnessa durante il test offline.

1. Annullare il wizard, provare un utente inesistente e un gruppo. Verificare che non ci siano modifiche. Installare indicando il primo utente standard, con credenziali amministrative separate.
2. Dopo logout/login, da Windows PowerShell 5.1 x64 dell’utente autorizzato eseguire `./tests/InstalledAccess.ps1 -Role Authorized -TestMachine`. Ripetere con l’altro utente e `-Role Unauthorized`. Lo script utilizza un file di prova a chiusura automatica e controlla le ACL. Non eseguirlo sul PC del ristorante.
3. Verificare menu Start, avvio senza UAC, percorso ProgramData, log, OCR PDF e immagini, backup locale ed esterno, riapertura e ripristino con dati sintetici. Ripetere con una struttura preesistente e ACL legacy. Controllare anche i permessi ereditati dei discendenti e che percorsi collegati vengano rifiutati.
4. Provare riparazione e una versione successiva, verificando anche il blocco con app aperta e il rifiuto del downgrade. Confrontare conteggi, importi, documenti e gruppi prima e dopo. Provare una migrazione reale da un archivio sintetico con schema precedente.
5. Disinstallare da Impostazioni, verificare rimozione dei file programma e del collegamento e conservazione dei dati. Reinstallare e riaprire lo stesso database. Ripetere con spazio disco insufficiente, ripristino da errore e permessi negati.
6. Registrare versione di Windows, hash, firma, esiti, anomalie e tempi. Bloccare la consegna se manca una verifica obbligatoria o se si verificano perdite di dati.
