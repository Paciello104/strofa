# Guida di Strofa 0.16.0

Strofa è un progetto ancora in evoluzione: funzioni e aspetto possono cambiare da una versione all'altra. Le novità di ogni versione sono in [NOVITA.md](NOVITA.md).

## Provarlo in un minuto

1. Scarica `Strofa.exe` dalla [pagina delle versioni](../../releases/latest). È un solo file e non richiede installazione.
2. Aprilo. Compare un pannello calmo, anche se Spotify sta già suonando.
3. Premi **Avvia visualizzatore**, in alto a destra. Scena e testo compaiono sullo schermo scelto, nel punto giusto del brano. Se non suona nulla, il visualizzatore aspetta e parte da solo.
4. Per cambiare aspetto premi **Personalizza aspetto**. Quando uno ti piace premi **Salva aspetto per questo brano**: il brano lo ritroverà identico.

Windows può mostrare un avviso, perché il file non è firmato: **Ulteriori informazioni**, poi **Esegui comunque**.

Per passare a una versione nuova, chiudi quella aperta con **Esci da Strofa**, dall'icona accanto all'orologio, e sostituisci il file. Impostazioni e brani restano.

## L'aspetto automatico

Senza fare nulla, un brano riceve caratteri, composizione e movimenti del suo artista, i colori della copertina, e a ogni ascolto uno sfondo e degli effetti nuovi, adatti a quella canzone. Se il risultato non ti piace:

- **Un altro sfondo per questo ascolto:** in **Personalizza → Sfondo**, **Un altro sfondo**. Per gli effetti, in **Personalizza → Effetti**, **Un'altra combinazione**.
- **Sempre lo stesso sfondo:** sceglilo dal menu **Scena**, nella stessa scheda, per il brano o per tutti. **Automatico**, la prima voce, torna a farlo scegliere a Strofa.
- **Un altro linguaggio per quell'artista:** in **Personalizza → Stile**, il menu **Linguaggio di** seguito dal suo nome. I linguaggi sono quindici. **Lascia scegliere a Strofa** torna alla scelta automatica.
- **Un aspetto preciso per quel brano:** quando ti piace quello che vedi, premi `Ctrl+S`. Da lì in poi vince su tutto.
- **Per tutti i brani:** in **Personalizza → Stile**, con **Tutti i brani** in alto, scegli che cosa fanno i brani senza un aspetto fissato.

| Scelta | Che cosa succede |
|---|---|
| **Per artista** | Il linguaggio resta quello dell'artista; sfondo ed effetti cambiano a ogni ascolto |
| **Sempre nuovo** | Cambiano anche stile e caratteri |
| **Sempre uguale** | Nessuna variazione |

Quando un brano comincia, Strofa aspetta testo e copertina prima di scegliere, al massimo due secondi e mezzo: intanto il fondo è scuro. Se arrivano dopo, cambiano i colori ma non lo sfondo.

## Wallpaper

Si accende dal pannello iniziale, dall'icona nella barra in alto (con la finestra abbastanza larga) o dal menu accanto all'orologio. Le regolazioni sono in **Impostazioni → Wallpaper** e valgono solo per il desktop: il visualizzatore non cambia.

- **Dove:** schermo principale, secondario, uno preciso o tutti, con una scena per ciascuno oppure una sola distesa. Con un solo schermo questa scelta non compare.
- **Che cosa si vede:** copertina, testo, titolo. **Spazio libero per le icone** tiene copertina e testo lontani dal lato che scegli.
- **Luce ed effetti:** luminosità, intensità, 15, 30 o 60 fotogrammi al secondo. **Attenua tutto** scurisce l'immagine senza cambiarne le tinte.
- **Altre regolazioni:** disposizione, dimensione del testo, velocità, durata del passaggio tra due brani, risparmio.

| Che cosa succede | Che cosa fa il wallpaper |
|---|---|
| Musica in pausa | Testo fermo al suo punto, ritmo che si smorza, effetti in movimento |
| Brano finito, Spotify chiuso | Resta l'ultima scena, senza testo |
| Schermo coperto da una finestra o da un gioco | Si ferma su quello schermo, e riprende al punto giusto del brano |
| **Sospendi Wallpaper** | Resta l'immagine, ferma |
| Lo disattivi, o esci da Strofa | Torna lo sfondo di Windows, che non è mai stato toccato |

Con il wallpaper acceso, chiudere il pannello non chiude Strofa. Se usi Wallpaper Engine sullo stesso schermo, mettilo in pausa: Strofa gli sta davanti, ma lavorerebbero entrambi.

## Overlay

Il testo sopra a ciò che stai facendo. Si accende dal pannello iniziale o con `Ctrl+Alt+O`; `Ctrl+Alt+L` lo sblocca per spostarlo e ridimensionarlo. L'aspetto è in **Impostazioni → Overlay**, per **Questo brano** o **Tutti i brani**.

Gli stili pronti cambiano come si vede, mai che cosa si vede e dove sta: **Naturale**, **Pulito**, **Sottotitoli**, **Discreto**, **Targa**, **Carta**, **Velo**, **Neon**. Da lì in poi regoli ciò che vuoi:

| Scheda | Che cosa puoi cambiare |
|---|---|
| **Stile** | Gli otto stili pronti, e il ritorno all'overlay di partenza |
| **Contenuto** | Frase del brano, frase su una riga o più frasi; copertina; barra audio; dimensione, allineamento, posizione; schermo e posto riservato a un brano |
| **Testo** | Font, spessore, opacità, colori (del brano, bianco, nero o scelti da te) |
| **Fondo** | Niente, velo sfumato, pannello o fascia; tinta, opacità, spazio, angoli, bordo |
| **Effetti** | Bagliore, contorno, ombra; entrata delle parole, quantità di movimento, che cosa fa in pausa |
| **Altro** | Quanto lavora; se compare nelle registrazioni dello schermo |

L'anteprima accanto mostra subito ogni modifica, anche se l'overlay è spento. Ciò che scegli qui non tocca visualizzatore e wallpaper.

Le regolazioni che in quel momento non avrebbero effetto non compaiono. Su un fondo chiaro il testo diventa scuro da solo.

**Quanto lavora:** **Automatico** arriva a circa 60 disegni al secondo, di più solo se le parole corrono. **Leggero** si ferma a 30. **Fluido** segue lo schermo. Quando nulla si muove, nessuno dei tre disegna.

## Le scene

Si scelgono in **Personalizza → Stile → Disposizione**.

| Scena | Che cosa mostra |
|---|---|
| **Come lo stile** | Testo e copertina dove li mette lo stile del brano |
| **Foto e brano** | La copertina con titolo e artista, il testo di fianco e uno sfondo a tutto schermo |
| **Elenco** | Copertina a sinistra e tutto il testo a destra, che scorre; la frase in corso si accende parola per parola |

**Questo brano** o **Tutti i brani** decide dove vale la scelta. Lo sfondo lo sceglie Strofa. Per avere sempre la copertina dietro al testo premi **La copertina** in **Personalizza → Sfondo**; per una foto tua, **Foto o video**.

## La copertina

Apri **Personalizza → Copertina**. L'interruttore la aggiunge o la toglie senza toccare lo stile del testo.

- Nell'anteprima trascinala per spostarla. L'angolo la ingrandisce, il cerchio la ruota.
- **Formato:** copertina, CD che gira, vinile, custodia 3D e altri.
- **Rispetto al testo → Accanto al testo:** il testo si sposta quanto serve, alla distanza che scegli.
- Più in basso trovi opacità, angoli, ombra, riflesso, bagliore, titolo e artista, entrata e uscita.

Se testo e sfondo ne seguono i colori si decide in **Personalizza → Colori**.

L'immagine è, nell'ordine, quella che scegli tu, quella del file audio, quella che il lettore passa a Windows. Se mancano tutte, il programma ne disegna una con i colori del brano.

Quella di Windows è piccola. Strofa cerca la stessa copertina più grande su [MusicBrainz](https://musicbrainz.org) e [Cover Art Archive](https://coverartarchive.org), inviando solo titolo, artista e album, una volta per album. Si spegne in **Impostazioni → Musica e testi → Cerca copertine grandi negli archivi aperti**.

## Sfondo ed effetti

Lo sfondo è in **Personalizza → Sfondo**, gli effetti in **Personalizza → Effetti**.

- **Sfondo:** **Automatico**, oppure uno dei 21 tipi, tra cui mare, tramonto, cielo notturno, aurora boreale, spazio, foresta, montagne, città di notte e dreamcore.
- **Foto e video tuoi:** premi **Foto o video**. Le foto possono muoversi con zoom, panoramica, profondità o onde. I video girano senza audio e ricominciano da capo.
- **Effetti:** 23, tra cui pioggia, gocce sul vetro, temporale, neve, nebbia, bolle, lucciole e stelle cadenti. Puoi sovrapporne fino a 8, riordinarli e metterli davanti al testo.
- **Effetti sull'immagine:** grana, nastro VHS, alone delle luci, alone della pellicola, distorsione liquida, disturbo digitale. Il disturbo scatta a tratti e con il brano in pausa di solito non si vede.
- **Stampa della foto:** due tinte, bianco e nero, retino, carta, pellicola, contrasto duro, con la sua intensità.

Clicca un livello per regolarne intensità, densità, velocità, direzione, dimensione, colore, opacità e profondità.

Finché **Protezione dai lampi** resta accesa in **Impostazioni → Qualità e movimento**, i fulmini del temporale sono solo un chiarore lento dentro le nuvole, e la barra audio si alza al massimo tre volte al secondo. Con musica molto veloce salta qualche colpo, ma resta a tempo.

## Barra audio

Una barra che si muove con il suono. È accesa da sola nei brani senza testo, per tutta la durata, e spenta in quelli con il testo.

In **Personalizza → Effetti → Barra audio** scegli, per questo brano o per tutti:

- **Quando:** **Automatica**, **Accesa** (sempre, anche insieme al testo), **Spenta**, oppure **Solo senza voce**: nell'introduzione, nelle pause lunghe e nel finale.
- **Dove sta:** **In primo piano** o **Nello sfondo**. Nello sfondo sta dietro a parole, copertina, particelle ed effetti, e si attenua quando c'è testo, quanto basta per leggerlo.
- **Forma:** nastri, linee, barre, punti, blocchi, rilievo, cerchio, anello, colline, fasci di luce, increspature, orizzonte. Il cerchio si mette attorno alla copertina, se c'è.
- **Movimento:** dal centro ai lati, verso sinistra, verso destra, sul posto.
- **Reazione al suono**, **Intensità**, **Altezza**, **Larghezza** e le due posizioni. Puoi anche trascinarla nell'anteprima; l'angolo la ingrandisce. Non copre il titolo.
- **Guarda la barra:** con **Solo senza voce** porta l'anteprima in una pausa del canto.

In **Impostazioni → Overlay → Contenuto** la nascondi solo da lì, oppure la tieni **Sempre accesa** anche se nel brano è spenta. In pausa si abbassa e si ferma.

Con un file audio la barra segue bassi, medi e alti. Con Spotify segue solo il volume del momento, perché Windows non dice altro. Nei tratti forti i picchi sono alti, in quelli piani bassi. Il primo brano dopo l'avvio non ha ancora un paragone: se comincia piano, l'inizio appare un po' più alto del dovuto.

## Salvare i brani

- **Salva aspetto per questo brano** (`Ctrl+S`) conserva testo, carattere, copertina, sfondo, effetti, tempi e, se è acceso, la posizione dell'overlay. Da quel momento è **fissata**: né gli ascolti né le scelte per tutti i brani la cambiano. I colori seguono la copertina, tranne quelli scelti da te.
- **Bozza:** ciò che modifichi si salva da solo dopo un attimo, anche senza `Ctrl+S`. Testi, tempi, carattere, colori, copertina, disposizione e foto restano; i dettagli degli effetti cambiano a ogni ascolto.
- **Torna all'aspetto fissato** annulla ciò che hai provato dopo.
- **Versioni di questo brano:** puoi tenerne più di una.
- **Salva da solo le modifiche** (in **Impostazioni → Brani e salvataggio**): se lo spegni, il programma chiede prima di perdere una modifica.

Live, remix e registrazioni di durata diversa hanno configurazioni separate.

**Preset tuoi:** in **Libreria → Preset** scrivi un nome e premi **Crea preset**. Conserva l'aspetto intero, overlay compreso, tranne la foto di sfondo. Dopo averlo ritoccato su un brano premi **Aggiorna**, seguito dal suo nome. Se riusi un nome esistente il pulsante diventa **Sostituisci**. Applicare, aggiornare e sostituire un preset si può annullare.

In **Libreria → Brani** puoi cercare, aprire una configurazione senza ascoltare il brano, copiarne l'aspetto su un altro, esportarla, eliminarla e ripristinarla. Il brano in ascolto e quello aperto sono sempre distinti: ciò che modifichi in un brano aperto da lì non va sul visualizzatore finché non lo ascolti.

## Da dove arriva il testo

Il programma usa la prima fonte disponibile:

1. un file scelto da te per quel brano;
2. un file con lo stesso nome del brano, accanto all'audio o nell'ultima cartella usata;
3. [LRCLIB](https://lrclib.net), un archivio pubblico gratuito.

A LRCLIB il programma invia solo titolo, artista, album e durata. LRCLIB non copre tutti i brani e **non dichiara una licenza sui testi**. Puoi spegnere la ricerca in **Impostazioni → Musica e testi**: da quel momento i testi non si cercano più, nemmeno se premi **Cerca su LRCLIB**. Se spegni anche la ricerca delle copertine, il programma non usa la rete.

Puoi trascinare insieme un file audio e il suo testo, anche con nomi diversi: il testo va al brano nuovo.

Formati accettati: LRC, SRT, VTT, TTML, Lyricsfile e testo semplice. **Editor avanzato → Testo e tempi** dice da dove viene il testo e se i tempi delle parole sono indicati o stimati; quelli stimati si vedono solo come contorno. Un testo senza tempi non viene sincronizzato a caso: lì puoi creare i tempi ascoltando il brano.

## Le sezioni

| Sezione | A che cosa serve |
|---|---|
| **Personalizza** | Stile, testo, colori, copertina, sfondo ed effetti, per questo brano o per tutti, con l'anteprima accanto |
| **Editor avanzato** | Scene, frasi, parole, punti chiave, tempi del testo, linea del tempo |
| **Libreria** | **Brani** con le loro versioni; **Preset** inclusi e tuoi |
| **Impostazioni** | Visualizzatore, Wallpaper, Overlay, OBS, Rete locale, Musica e testi, Brani e salvataggio, Qualità e movimento, Scorciatoie, Avanzate |

**Avvia visualizzatore** resta in alto a destra in tutte. Il nome Strofa, a sinistra, riporta al pannello iniziale.

### Modificare una frase o una parola

1. Apri **Editor avanzato** e scegli **Frase** o **Parola**.
2. Clicca la frase nella fascia in basso: l'anteprima la ripete.
3. Trascinala nell'anteprima. L'angolo la ingrandisce, il cerchio la ruota.

Un pallino chiaro segna i valori cambiati a quel livello: cliccalo per tornare al valore precedente. `Ctrl+Z` annulla.

### Creare o correggere i tempi

1. Apri **Editor avanzato → Testo e tempi**.
2. Premi il pulsante per creare o rifare i tempi ascoltando, fai partire il brano e premi `Invio` all'inizio di ogni frase.
3. Rifinisci trascinando i bordi di frasi e parole nella fascia in basso.

Se smetti prima della fine, premi **Continua con le frasi senza tempo** per riprendere. Il file originale non viene toccato.

## Tasti

| Tasto | Azione |
|---|---|
| `Ctrl+Alt+O` | Mostra o nasconde l'overlay, ovunque |
| `Ctrl+Alt+L` | Sblocca l'overlay per spostarlo; di nuovo per bloccarlo |
| `Ctrl+S` | Salva l'aspetto per questo brano (nel pannello) |
| `Ctrl+Z`; `Ctrl+Y` o `Ctrl+Maiusc+Z` | Annulla; ripete (nel pannello) |
| `Spazio`, `←`, `→` | Pausa, indietro e avanti di 5 secondi (solo file locali) |
| `+` `-` | Anticipa o ritarda il testo di 50 ms per quel brano |
| `1`-`9`, `0` | Composizione fissa, composizione automatica |
| `F11`, doppio clic | Visualizzatore a schermo intero |
| `Esc` | Sul visualizzatore: chiude il menu, poi esce dallo schermo intero |
| `Tab`, frecce, `Invio`, `Spazio` | Passano da un comando all'altro e li attivano |
| `Maiusc` e trascina | Sposta un cursore con più precisione; doppio clic lo riporta al valore di partenza |
| `D` | Diagnostica |
| `Invio` o `Spazio`, `Esc` | Mentre crei i tempi: segna la frase, smetti |
| `Canc` | Elimina il punto chiave scelto (nel pannello) |

L'elenco completo è in **Impostazioni → Scorciatoie**. I tasti senza `Ctrl+Alt` funzionano quando il pannello o il visualizzatore è in primo piano, quindi non disturbano un gioco.

Se il visualizzatore, il wallpaper, l'overlay o l'uscita OBS sono attivi, chiudere il pannello non ferma il programma. Per riaprirlo fai doppio clic sull'icona accanto all'orologio; per uscire usa **Esci da Strofa** nel suo menu.

## Spotify

Il programma legge da Windows titolo, artista, copertina, durata, stato e posizione. Per la barra audio legge anche il livello del volume, lo stesso numero che muove la barra di Spotify nel mixer di Windows. Non si collega al tuo account, non riceve né registra l'audio e non comanda Spotify: per questo gli altri effetti reagiscono alla musica solo con i file locali.

## OBS

1. In **Impostazioni → OBS** scegli il formato e accendi **Uscita per OBS attiva**. La finestra sta appena fuori dallo schermo.
2. In OBS aggiungi una sorgente **Cattura la finestra** e scegli `Strofa · uscita OBS`.
3. Come **Metodo di acquisizione** scegli **Moderna (WGC)**. Con BitBlt il fondo diventa nero.
4. Per i bordi più puliti fai clic destro sulla sorgente e scegli **Metodo fusione → SRGB OFF**.

## Limiti noti

- **Schermo intero esclusivo:** Windows non mostra nessuna finestra sopra il gioco. Usa la modalità finestra senza bordi.
- **Ripetizione del brano:** Spotify non dice quando un ascolto ricomincia. Il programma lo capisce quando il brano arriva in fondo e torna all'inizio. Se lo riporti tu all'inizio negli ultimi tre secondi, lo conta come un ascolto nuovo.
- **Font:** WOFF e WOFF2, i formati delle pagine web, non si possono importare. Un preset esportato contiene il nome del font, non il file.
- **Wallpaper:** sta in una parte di Windows che Microsoft non documenta. Se un aggiornamento la cambia, Strofa lo spegne, avvisa e lascia il desktop com'era.

## Schermi in rete locale

Mostra il testo sul telefono e sulle TV di casa, dal loro browser. Si accende da **Impostazioni → Rete locale** ed è sempre spenta all'avvio. Per ora agli schermi arrivano solo il brano di prova e una simulazione. È un esperimento: finora è stato provato solo con il browser dello stesso PC, non con telefoni o TV veri.

## Avviarlo con opzioni

`Strofa.exe [file audio] [opzioni]`

| Opzione | Effetto |
|---|---|
| `--visualizzatore` | Apre subito anche il visualizzatore |
| `--area-notifica` | Parte solo con l'icona accanto all'orologio, senza pannello |
| `--dati <cartella>` | Usa un'altra cartella per impostazioni e brani, senza toccare i tuoi |

## Dove salva i dati

In `%APPDATA%\Strofa`: impostazioni, preset, testi e copertine trovati, linguaggi di artisti e album (`identita.json`), font importati (`caratteri`) e un file per ogni brano, con la copia precedente. Foto e video restano dove sono: se li sposti, vanno scelti di nuovo. Nessun account, nessuna telemetria. Per rimuovere tutto cancella quella cartella e il programma.

## Ricompilare

Serve solo per modificare il codice: per usare il programma basta l'exe.

1. Installa l'SDK di [.NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) per Windows x64.
2. Apri PowerShell in questa cartella ed esegui `powershell -ExecutionPolicy Bypass -File pubblica.ps1`.
3. Trovi il risultato in `pubblicato\Strofa.exe`.

La prima volta serve internet, perché .NET scarica da Microsoft il runtime da includere.

I controlli automatici sono nella cartella `prove`. Si lanciano con `dotnet run --project prove -c Release -- <comando>`, per esempio:

| Comando | Che cosa controlla |
|---|---|
| `logica` | Testi, tempi, salvataggi |
| `regressioni 1` … `regressioni 6` | I difetti già corretti |
| `tempi controlli` | La sincronizzazione delle parole |

L'elenco completo è in `prove/Program.cs`. Alcune prove aprono finestre.
