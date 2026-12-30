# Strofa

**I testi delle canzoni, animati a tempo di musica, sul tuo PC Windows.**

Avvia una canzone su Spotify o apri un file audio: Strofa trova il testo e lo mostra parola per parola, con colori, sfondi ed effetti scelti per quel brano.

### [⬇ Scarica l'ultima versione](../../releases/latest)

Un solo file, `Strofa.exe`. Non si installa e non chiede account.

> [!IMPORTANT]
> **Strofa è un progetto ancora in evoluzione.** Funziona e si può usare, ma troverai difetti, e funzioni e aspetto possono cambiare da una versione all'altra. Anche il nome è provvisorio. Se hai un'idea o qualcosa non va, **[scrivi un consiglio](../../issues/new?template=consiglio.yml)**.

![Nove momenti dello stesso brano di prova, con tre linguaggi visivi diversi](docs/immagini/scene.jpg)

## Che cosa fa

- **Testo a tempo**, parola per parola quando i tempi esistono. Se si conosce solo l'inizio delle frasi, il resto è stimato.
- **Un aspetto per ogni canzone.** I colori vengono dalla copertina, lo stile segue l'artista, sfondo ed effetti cambiano a ogni ascolto. Se un risultato ti piace lo salvi, e quel brano lo ritrova identico.
- **Tre modi di vederlo**, anche insieme: a schermo intero, sul desktop dietro alle icone, oppure sopra ai giochi e agli altri programmi.
- **Tutto regolabile:** caratteri, colori, copertina, 21 tipi di sfondo, 23 effetti, barra audio, foto e video tuoi.
- **Uscita per OBS**, per chi registra o trasmette.
- **Protezione dai lampi** accesa in partenza, e movimento ridotto per chi lo preferisce.

![Il pannello di Strofa, con l'anteprima e la scelta dello sfondo](docs/immagini/pannello.jpg)

<details>
<summary>Altre immagini</summary>

Lo stesso istante di una canzone con venti sfondi diversi:

![Venti sfondi](docs/immagini/sfondi.jpg)

Gli otto stili pronti per il testo sopra agli altri programmi:

![Otto stili dell'overlay](docs/immagini/overlay.png)

</details>

## Come si usa

1. Scarica `Strofa.exe` dalla [pagina delle versioni](../../releases/latest) e aprilo.
2. Avvia una canzone su Spotify, oppure trascina un file audio nella finestra.
3. Premi **Avvia visualizzatore**.

**Windows può mostrare un avviso**, perché il file non ha una firma digitale. Se vuoi aprirlo lo stesso, premi **Ulteriori informazioni** e poi **Esegui comunque**. Nella pagina di ogni versione trovi il codice SHA-256 per controllare che il file sia quello originale, e puoi sempre compilarlo da solo.

La guida completa è in [LEGGIMI.md](LEGGIMI.md), le novità in [NOVITA.md](NOVITA.md).

**Che cosa serve:** Windows 11 a 64 bit. Dovrebbe funzionare anche su Windows 10 dalla versione 2004, ma lì non è stato provato. Il programma è in italiano.

## Che cosa ancora non va

- **I testi non ci sono per tutte le canzoni**, e la precisione dipende da chi ne ha scritto i tempi. Con `+` e `-` sposti il testo di 50 millesimi.
- **Con Spotify la barra audio segue solo il volume**, perché Windows non dice altro. Bassi, medi e alti ci sono con i file audio.
- **Nei giochi a schermo intero esclusivo** il testo non si vede: serve la modalità finestra senza bordi.
- **Gli schermi in rete locale** (telefono e TV) sono un esperimento: mostrano solo una prova.
- **È stato provato su un solo computer.** Se sul tuo si comporta male, [dillo](../../issues/new?template=consiglio.yml).

## Privacy

Strofa non ha account, pubblicità o statistiche d'uso. Impostazioni e brani restano in `%APPDATA%\Strofa`.

Usa Internet per due cose, che puoi spegnere in **Impostazioni → Musica e testi**:

| Servizio | Che cosa riceve | A che cosa serve |
|---|---|---|
| [LRCLIB](https://lrclib.net) | Titolo, artista, album, durata | Trovare il testo |
| [MusicBrainz](https://musicbrainz.org) e [Cover Art Archive](https://coverartarchive.org) | Titolo, artista, album | Trovare una copertina più grande |

Strofa non entra nel tuo account Spotify e non registra la musica: legge da Windows che cosa sta suonando e a che punto è.

## Consigli e segnalazioni

Il modulo è **[qui](../../issues/new?template=consiglio.yml)**. Serve un account GitHub gratuito, e ciò che scrivi è pubblico. Prima dai un'occhiata ai [consigli già arrivati](../../issues): se c'è già il tuo, aggiungi un 👍.

## Per chi programma

C# su .NET 10, grafica con Direct3D 11 e DirectWrite, nessuna libreria esterna.

```powershell
dotnet run --project app -c Release
```

| Cartella | Contenuto |
|---|---|
| `app` | Il programma |
| `prove` | Controlli automatici e strumenti di misura |
| `esempi` | Un brano di prova originale con il suo testo |
| `docs` | Come funzionano la sincronizzazione e la barra audio, con le misure |

Per creare l'eseguibile unico vedi [Ricompilare](LEGGIMI.md#ricompilare).

## Diritti

Il progetto **non ha ancora una licenza**: puoi leggere il codice e usare il programma, ma per riutilizzarne parti altrove chiedi prima.

Strofa non contiene canzoni, testi o copertine di altri. I testi trovati su LRCLIB appartengono ai rispettivi autori. Il progetto non è legato a Spotify, Microsoft, LRCLIB o MusicBrainz: i loro nomi servono solo a dire con che cosa funziona.

---

**English:** Strofa shows animated, time-synced lyrics on Windows for whatever is playing in Spotify or for local audio files: full screen, as a live desktop background, or as an overlay. It is a work in progress and the interface is currently in Italian only. [Download](../../releases/latest) · [Send a suggestion](../../issues/new?template=consiglio.yml) (English is fine).
