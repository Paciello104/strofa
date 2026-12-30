# Sincronizzazione dei testi veloci (0.16.0)

La richiesta: nelle canzoni con molte parole in poco tempo il testo restava indietro. Trovare la causa, correggerla e misurare quanto migliora.

Le prove separano sempre due cose:

- **il motore**: quando una parola si legge sullo schermo, rispetto all'istante scritto nel testo;
- **i dati**: quanto l'istante scritto nel testo è vicino alla voce.

La 0.16.0 migliora molto il primo e un po' il secondo, solo dove i tempi delle parole mancano.

## 1. La causa

**Le animazioni avevano una durata fissa.** Una parola impiegava da 0,36 a 1,15 secondi per arrivare al suo posto, anche quando la successiva veniva cantata dopo un decimo di secondo. Partiva all'istante giusto, ma si leggeva dopo.

![Una frase con una parola ogni 0,12 secondi, prima](20-immagini/rap-prima.png)

*Prima. Ogni riquadro è 60 millesimi dopo l'inizio di una parola. Le parole sono ancora sfocate e quella nuova si vede appena.*

![La stessa frase, gli stessi istanti, dopo](20-immagini/rap-dopo.png)

*Dopo. La parola cantata si legge, quelle prima sono ferme e nitide.*

| Causa, dentro Strofa | Effetto misurato sulla 0.15.0 |
|---|---|
| Ingressi a durata fissa | Metamorfosi leggibile 511 ms dopo l'attacco, Scorrimento 180, Liquida 178, Spinta 144, Dissolvenza 136, anche nelle canzoni lente |
| Frase vecchia sullo schermo per almeno 0,3 s dopo la sua ultima parola | Nel rap copriva quella nuova per 453 ms |
| Fotogramma disegnato per l'istante in cui lo si calcola, non per quello in cui lo si vede | Da 17 a 30 ms di ritardo su ogni parola, secondo la frequenza |
| Piccoli errori di posizione riassorbiti di un decimo al secondo | Un errore di 0,2 s durava 2 s |
| Karaoke ed elenco: le parole lunghe si accendono piano dalla prima lettera | Attacco visibile fino a 158 ms dopo |

| Causa, nei dati | Quanto pesa |
|---|---|
| Testi con il tempo delle sole frasi | 18 dei 61 testi salvati. Le parole si stimano |
| Parole diverse con lo stesso tempo, o quasi | Dove capita, l'errore tipico è di 385 ms. Ridistribuirle non aiuta: è stato provato |
| Frasi spostate di oltre 0,3 s rispetto alla voce | In circa un file con le parole su cinque |

**Che cosa non era la causa.** Non c'è una coda di animazioni: ogni fotogramma si calcola da zero dalla posizione del brano, quindi un fotogramma perso non lascia ritardi. L'orologio non accumula errore, perché si riallinea a ogni notizia di Spotify. Gli arrotondamenti sono sotto il millesimo.

## 2. Che cosa cambia

**Ogni parola ha il tempo che le spetta.** Per ciascuna si calcola quanto manca alla successiva e quanto è passato dalla precedente. Da lì vengono la durata dell'ingresso, l'anticipo con cui parte, l'ampiezza del movimento, la cascata delle lettere e la durata del bagliore. In una strofa lenta i movimenti restano ampi; in una rappata si accorciano. Il passo cambia parola per parola, anche dentro la stessa frase.

**La parola si legge nel suo istante.** Per ognuno dei quindici ingressi è stato misurato quando la parola diventa leggibile. L'ingresso parte prima di quel tanto. Se non c'è spazio per anticipare, va più in fretta.

**La frase nuova ha la precedenza.** Se il canto non lascia respiro, la vecchia lascia leggere la sua ultima parola e se ne va subito.

**Si disegna ciò che si vedrà.** Ogni fotogramma mostra il testo nell'istante in cui comparirà sullo schermo. Il ritardo di consegna è stato misurato sui due monitor di questo PC: circa 12 ms a 165 Hz e 15 ms a 60 Hz. A questo si aggiunge metà del tempo in cui il fotogramma resta fermo. Vale per Visualizzatore, Overlay e Wallpaper.

**Un errore di posizione sparisce in 0,4 secondi**, qualunque sia, senza mai far tornare indietro il testo. Oltre 0,3 s si considera uno spostamento e si salta subito.

**Dopo un salto tra frasi brevissime** la frase giusta c'è subito.

## 3. Quando i tempi delle parole mancano

La stima di prima divideva la frase in base ai gruppi di vocali. Quella nuova tiene conto di:

- sillabe, con la *e* muta di inglese e francese, gli accenti, il cirillico, il greco, il coreano e i caratteri giapponesi e cinesi;
- lunghezza della parola;
- pausa dopo virgole e punti;
- ultima parola della frase, che nel canto si allunga;
- durata disponibile.

È stata regolata su 79 canzoni annotate da persone e 36 sincronizzate a mano. Aggiungere il ritmo medio del brano non migliora nulla, quindi non c'è.

**Dove la stima non basta si mostra la frase.** Pensavo che cedesse nelle frasi fitte. I dati dicono il contrario: lì indica la parola giusta o quella accanto nel 95% del tempo. Cede quando alla frase avanza molto spazio, perché da qualche parte c'è una pausa che nessuno ha scritto. In quel caso la frase compare tutta insieme al suo attacco, che è un tempo vero. Capita a circa il 15% delle frasi.

| Errore della stima, 28.063 parole | Prima | Dopo |
|---|---|---|
| Tutte le parole, errore tipico | 200 ms | 175 ms |
| Parole ancora mostrate una per una, errore tipico | 200 ms | 152 ms |
| Parole mostrate una per una con oltre 1 s di errore | 6,4% | 2,7% |

I tempi veri delle parole hanno sempre la precedenza e non vengono mai modificati.

## 4. Misure

### Il motore

Una parola è «in tempo» se si legge tra 125 ms prima e 45 ms dopo il suo istante. Sono le soglie oltre le quali, secondo l'[ITU](https://en.wikipedia.org/wiki/Audio-to-video_synchronization), si comincia a notare uno scarto tra suono e immagine.

| Brani di prova, tutti gli ingressi e le composizioni | In tempo, prima | Dopo | 95% delle parole entro, prima | Dopo |
|---|---|---|---|---|
| Rap velocissimo | 65% | 100% | +314 ms | +12 ms |
| Hip-hop | 65% | 98% | +252 ms | +26 ms |
| Trap | 63% | 99% | +336 ms | +16 ms |
| J-Rock e J-Pop | 68% | 99% | +390 ms | +14 ms |
| Funk brasiliano | 64% | 99% | +244 ms | +16 ms |
| Molte parole di seguito | 63% | 99% | +342 ms | +16 ms |
| Lento | 60% | 97% | +512 ms | +34 ms |
| Cambi di velocità | 64% | 98% | +382 ms | +14 ms |
| Voci sovrapposte | 64% | 99% | +252 ms | +28 ms |

I brani di prova sono scritti apposta con il ritmo tipico di quei generi: non sono canzoni vere. Le canzoni vere sono qui sotto.

| 42 canzoni della libreria con i tempi delle parole, 41.441 parole | Prima | Dopo |
|---|---|---|
| Parole in tempo | 58% | 99% |
| 95% delle parole leggibile entro | +512 ms | +32 ms |
| Animazioni che finiscono dopo la parola successiva | 35% | 6% |
| Con meno di 0,1 s tra una parola e l'altra | 91% | 32% |
| Parole mai leggibili | 248 | 37 |

### Sullo schermo, alle varie frequenze

Calcolato dal movimento vero più il ritardo di consegna misurato.

| Frequenza | Scarto tipico, prima | Dopo | In tempo, prima | Dopo |
|---|---|---|---|---|
| 30 FPS | +64 ms | −4 ms | 28% | 100% |
| 60 FPS | +51 ms | −3 ms | 41% | 100% |
| 120 FPS | +45 ms | −2 ms | 50% | 100% |
| 144 FPS | +44 ms | −2 ms | 51% | 100% |
| 60 FPS, un fotogramma su cinque perso | +63 ms | −1 ms | 35% | 98% |
| 60 FPS, blocchi di 0,3 s | +56 ms | −2 ms | 39% | 96% |

Nel secondo dopo un blocco non resta alcun ritardo.

### Le tre modalità

Il programma vero, con Visualizzatore, Overlay e Wallpaper accesi insieme su un desktop separato. Di ogni fotogramma si legge quale istante del testo mostra. Lo scarto comprende il ritardo di consegna.

| Scarto dal suono | Prima | Dopo |
|---|---|---|
| Visualizzatore a 30, 60, 120, 144 FPS | +30, +21, +17, +17 ms | 0 ms |
| Overlay a 30, 60, 120, 144 FPS | +30, +21, +17, +17 ms | da 0 a +0,2 ms |
| Wallpaper a 30 e 60 FPS | +30, +22 ms | +0,2 ms |
| Primo fotogramma dopo un blocco di 0,3 s, a 60 FPS | da +23 a +30 ms | da 0 a +6 ms |

Il Wallpaper ha un massimo di 60 fotogrammi al secondo, come prima.

### Il lavoro per il PC

Con animazioni più brevi il testo sta fermo più a lungo, e l'overlay ridisegna solo ciò che cambia: nelle 42 combinazioni di prova disegna il 42% dei fotogrammi, prima il 64%. Una parte del guadagno è stata spesa per essere più precisi quando il testo è quasi fermo. Una parola divisa in lettere, quando ha finito di muoversi, torna un pezzo solo.

Lungo la strada sono emersi due difetti di disegno che c'erano già, ora corretti: un segno sotto le parole poteva comparire a scatti, e tra due lettere poteva accendersi per un attimo una riga larga un pixel.

La scelta di stile, sfondo ed effetti non cambia: il ritmo del brano su cui si basa è lo stesso della 0.15.0, verificato sui 61 testi della libreria.

## 5. Che cosa resta

- **Il testo non può essere più preciso dei suoi tempi.** Nei file con le parole l'errore tipico rispetto alla voce è di 92 ms, e qualcuno è spostato di più. `+` e `-` spostano il testo di 50 ms.
- **Le stime restano stime.** Metà delle parole stimate sbaglia di oltre 150 ms. Andare oltre richiede di ascoltare la voce, cioè di elaborare l'audio di Spotify: Strofa non lo fa.
- **Parole a meno di un decimo di secondo.** Si leggono in tempo, ma una su tre finisce di muoversi quando è già cominciata la successiva: in quel tempo passano cinque o sei fotogrammi.
- **Due frasi principali cantate insieme** nel karaoke a una riga: le ultime parole della prima non trovano posto. Nella libreria succede in 2 passaggi su 3.237, per 40 ms al massimo.
- **Il ritardo di consegna è una costante**, misurata su questi due monitor. Il ritardo interno del monitor o del televisore, e quello delle cuffie Bluetooth, non si possono leggere da Windows. Se c'è, si compensa con `+` e `-`.

## 6. Tecniche studiate

| Tecnica | Che cosa se ne è preso |
|---|---|
| [TTML di Apple](https://help.apple.com/itc/videoaudioassetguide/en.lproj/itc8c2e23e9a.html) | Tempi per parola o sillaba, frasi della stessa voce che non si accavallano, cori a parte. Strofa leggeva già TTML e LRC esteso; ora ne rispetta i tempi anche sullo schermo |
| [Apple Music-like Lyrics](https://github.com/amll-dev/applemusic-like-lyrics) | L'animazione dura quanto la parola. Studiato il comportamento, nessun codice copiato |
| [Audio nei videogiochi, Godot](https://docs.godotengine.org/en/stable/tutorials/audio/sync_with_audio.html) | Posizione ricavata dall'audio a ogni fotogramma e ritardo di uscita compensato |
| [Interpolazione dell'orologio](https://itch.io/blog/744936/the-right-way-to-interpolate-the-audio-playback-time-unity) | Errori piccoli assorbiti in fretta, errori grandi corretti subito |
| [Consegna dei fotogrammi, DXGI](https://learn.microsoft.com/en-us/windows/win32/api/dxgi/nf-dxgi-idxgiswapchain-getframestatistics) | Usata per misurare il ritardo. Non durante l'uso: con più schermi i dati non sono affidabili |
| [Allungamento a fine frase nel canto](https://mtg.upf.edu/node/3266) | L'ultima parola della frase dura di più nella stima |
| Allineamento automatico tra audio e testo | Non applicato: servirebbe registrare lo streaming |

## 7. Ripetere le misure

Con l'eseguibile delle prove:

- `prove tempi` e `prove tempi <cartella dei testi>`: le tabelle del motore;
- `prove tempi frequenze`: 30, 60, 120, 144 FPS e fotogrammi persi;
- `prove tempi modi <audio>`: Visualizzatore, Overlay e Wallpaper;
- `prove tempi schermo`: il ritardo di consegna dei monitor collegati;
- `prove tempi stima <cartella>`: la precisione della stima;
- `prove tempi controlli`: i 27 controlli che impediscono di tornare indietro.
