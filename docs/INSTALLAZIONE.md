# RistoManager per Windows · Guida all’installazione

**Versione di prova 0.11.0 per collaudo interno.** Il pacchetto non è firmato. Usarlo solo in una macchina virtuale di prova con dati sintetici. Non installarlo sul PC di produzione. Per il rilascio al cliente usare la versione firmata e convalidata.

## Prima di iniziare

Serve Windows x64 aggiornato, build 19041 o successiva, con i componenti Windows PowerShell 5.1 e .NET Framework 4.8 di Windows disponibili. Il programma include .NET 10, SQLite e il riconoscimento delle fatture in italiano. Ollama è facoltativo. Non sono richiesti Visual Studio o strumenti di sviluppo.

1. Individua l’account della persona che userà il gestionale. Per esempio, se il PC si chiama CASSA e l’utente è Maria, il nome da indicare è `CASSA\Maria`. Per un account di dominio usa `DOMINIO\utente`. Puoi leggere il nome eseguendo `whoami` nel terminale della persona interessata.
2. Se il programma è già in uso, crea una copia dal pannello **Backup e ripristino** su un supporto esterno. Verifica che il salvataggio sia riuscito. Conserva la copia in un luogo protetto.
3. Chiudi RistoManager in tutte le sessioni Windows. Assicurati di avere spazio per il programma e per le copie di sicurezza del database.

## Installazione

1. Apri il file **RistoManager-0.11.0-win-x64-Setup.exe** fornito dall’installatore. Controlla origine e firma del pacchetto destinato alla produzione. Se la provenienza non è verificabile, interrompi la procedura.
2. Autorizza l’installazione con le credenziali di un amministratore nella richiesta di Windows.
3. Nel campo di RistoManager indica l’account da autorizzare. Non digitare la password. Verifica il nome e conferma **Installa o aggiorna**.
4. Attendi il completamento. Riavvia il computer se richiesto. Altrimenti disconnetti l’utente da Windows, quindi accedi nuovamente. Bloccare lo schermo non aggiorna i gruppi della sessione.
5. Apri **RistoManager** dal menu Start con l’account autorizzato. Il primo avvio prepara il database o applica gli aggiornamenti necessari dopo la copia preventiva prevista. Verifica subito un backup manuale.

## Cosa cambia nel PC

- Il programma viene installato in `C:\Program Files\RistoManager` nella configurazione Windows standard. Compare nel menu Start e tra le applicazioni installate.
- Il runtime Microsoft Visual C++ x64 viene installato o aggiornato per il riconoscimento dei documenti.
- Il gruppo locale `RistoManagerDataUsers` riceve la possibilità di leggere, modificare ed eliminare i file nelle cartelle `Data` e `Logs` di `C:\ProgramData\RistoManager`. I membri hanno accesso anche a fatture e copie locali. Autorizza solo persone di fiducia. Gli utenti non diventano amministratori.
- Il setup reimposta le autorizzazioni delle due cartelle e dei file contenuti. Eventuali permessi speciali precedenti vengono sostituiti. Gli account già nel gruppo restano autorizzati. Per aggiungere altri utenti o revocare accessi rivolgersi all’amministratore Windows.
- Il gestionale non chiede privilegi amministrativi nell’uso quotidiano. Il setup non installa Ollama e non scarica modelli.

## Aggiornare o disinstallare

Per aggiornare, conserva prima un backup esterno e avvia il nuovo Setup. Per disinstallare usa **Impostazioni → App → RistoManager → Disinstalla**. I dati, i documenti, le copie locali, i log e il gruppo restano sul PC. Anche Visual C++ può essere usato da altri programmi e rimane installato. Proteggi o trasferisci i dati prima di cedere il PC.

Se l’avvio segnala SQLite 14, annota il messaggio e il percorso. Verifica l’account autorizzato e il nuovo accesso a Windows con il tecnico. Non eliminare il database, i file WAL o le copie. Se l’installazione fallisce, conserva il codice di errore e contatta l’assistenza prima di riprovare.
