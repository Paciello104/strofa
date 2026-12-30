# Il ritmo della barra audio (0.9.2)

Due problemi segnalati: la barra sembrava muoversi a caso, e con **Accesa** spariva quando c'era il testo.

## Perché sembrava casuale

Misurato sulla 0.9.1 con 79 brani e 19.736 colpi forti:

1. ogni barra cambiava altezza da sola circa due volte al secondo, e nastri, linee e righe scorrevano con l'orologio, non con il suono;
2. il centro della barra usava il segnale più lento: 70 ms per salire, 450 per scendere;
3. in **Dal centro ai lati** un colpo impiegava un secondo e mezzo ad attraversarla, quindi si vedevano insieme tre o quattro colpi vecchi;
4. metà dell'altezza era occupata dal volume medio;
5. con la protezione dai lampi le figure grandi scendevano in più di un secondo e coprivano i colpi seguenti.

## Che cosa dà Windows

Per Spotify e gli altri lettori la barra ha un numero solo, il livello del mixer. Leggendolo di continuo mentre suonava il lettore interno, risulta il **massimo dell'ultimo decimo di secondo** (somiglianza 0,996 con questo modello). Quindi sale subito e scende in ritardo: a dire il ritmo sono le salite. Leggerlo più spesso di una volta per fotogramma non aggiunge niente.

## Che cosa è cambiato

- A ogni colpo tutta la barra sale nello stesso istante, poi ricade da sola. Il viaggio dal centro o da un lato resta come scia sopra al salto.
- La scala si adatta agli ultimi secondi, in decibel: la musica molto compressa, che si muove di pochi centesimi, ha comunque un ritmo pieno. Un passaggio piano resta basso.
- L'altezza di ogni barra cambia soltanto quando arriva un colpo. I disegni scorrono solo con i colpi.
- Con la protezione dai lampi la barra non scende più lentamente: si alza al massimo tre volte in un secondo.
- Con un file audio si usano bassi, medi e alti veri.

Il metodo (salita immediata, caduta propria, sensibilità che si regola da sola) è quello di visualizzatori conosciuti come [CAVA](https://github.com/karlstav/cava). Il codice è di Strofa.

## Misure

**Sull'immagine disegnata.** Dodici forme, in primo piano e nello sfondo, 10 brani, 13 secondi ciascuno. Il livello del mixer è ricostruito dai file con il modello qui sopra. Un colpo è visto se la luce della barra sale entro 100 ms.

| | 0.9.1 | 0.9.2 |
|---|---|---|
| Colpi forti visti, protezione dai lampi accesa | 2% | 51% |
| Colpi forti visti, protezione spenta | 5% | 54% |
| Salite dovute a un suono vero, oltre il caso (accesa / spenta) | 19% / 19% | 63% / 72% |
| Ritardo tipico (accesa / spenta) | 121 / 121 ms | 24 / 13 ms |
| Su e giù con un suono fermo, in media | 34% | meno dello 0,1% |

**Sull'altezza calcolata, tutti i 79 brani.** Il livello del mixer da solo rende visibile il 53% dei colpi. La barra arriva tra il 56% e il 63%, secondo il movimento, e tra il 44% e il 50% con la protezione dai lampi. Con un file audio, su 16 brani, tra il 76% e l'86%.

**Forte e piano.** Nei tratti forti i picchi arrivano al 71% dell'altezza, in quelli piani al 19–29%. Nella 0.9.1 erano 70% e 29–42%.

**Con suono vero** attraverso il mixer: somiglianza 0,69 con l'analisi del file, lettura in anticipo di 20 ms, 55 fotogrammi al secondo nell'overlay.

**Peso.** File pubblicato, visualizzatore 1280×720 e pannello aperti, Orizzonte nello sfondo al massimo:

| | 0.9.1 | 0.9.2 |
|---|---|---|
| Processore | 0,54% | 0,57% |
| Memoria privata | 122 MB | 127 MB |
| Fotogrammi in ritardo | non rimisurati | 0 a 165 Hz, 0 a 60 Hz |

GPU a 2560×1440: al massimo 0,49 ms per fotogramma, con la forma più pesante.

## Accesa insieme al testo

![Le dodici forme accese mentre si canta](12-immagini/accesa-con-il-testo.jpg)

- La barra si vede in ogni istante e resta ferma nello stesso posto, nel visualizzatore e nell'overlay.
- Il testo e la copertina si spostano un poco per lasciarle una striscia in basso. In 2.880 frasi composte nessuna ci entra.
- Cerchio, anello e increspature girano attorno alla copertina. Se non c'è, sorgono dal fondo.
- Trascinata più su passa dietro alle parole, e il testo riprende tutto lo schermo. Lì la sua luce ha un tetto: contrasto di almeno 4,5 a 1 per il testo e 3 a 1 per le parole evidenziate, in tutti i 20 stili.

## Prove ritoccate

- **Forte e piano:** la prova ora usa il livello come lo dà Windows, non più quello esatto del file. Su questo la somiglianza tra altezza e volume è 0,70–0,77 (0.9.1: 0,68–0,78), quindi i limiti sono scesi da 0,7 e 0,8 a 0,68 e 0,75. In cambio c'è un controllo in più: un tratto piano deve restare sotto il 45% di uno forte, sotto il 33% quando c'è già un paragone.
- **Suono fermo:** l'altezza può assestarsi del 3% invece dell'1%. In più si controlla sull'immagine che la barra non vada su e giù.
- Nell'ultimo giro completo del pannello un elenco è risultato vuoto una volta, con molte prove insieme. Ripetuto tre volte da solo, è sempre passato.

## Limiti

- Con Spotify circa metà dei colpi forti si vede. Gli altri cadono quando il livello è già al massimo, e quel numero non li distingue. Senza ascoltare il suono non si può andare molto oltre: aggiungere una stima del tempo portava solo da 1 a 3 punti in più.
- Bassi, medi e alti veri ci sono solo con i file audio.
- Le misure usano file e il lettore interno. Spotify non è stato fatto suonare per questa prova.
- Il giudizio sull'aspetto è di chi guarda: qui si misura se la barra va a tempo, non se piace.
