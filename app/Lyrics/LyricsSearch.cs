using Strofa.Media;
using Strofa.Profiles;

namespace Strofa.Lyrics;

/// <summary>Come arriva un testo: perché mancava, perché l'utente l'ha chiesto, o perché ce n'è uno migliore di quello in uso.</summary>
enum Arrival { Missing, Asked, Better }

/// <summary>
/// La ricerca in rete del testo del brano in ascolto. Ne corre una alla volta, e la risposta serve solo se il brano e il suo testo
/// sono ancora quelli di quando è partita. Va usata dal ciclo principale, che riceve l'esito tramite <paramref name="post"/>.
/// </summary>
/// <param name="allowed">La preferenza dell'utente: si ricontrolla prima di ogni richiesta e quando arriva la risposta.</param>
/// <param name="found">Riceve il brano, il file con il testo e perché arriva.</param>
sealed class LyricsSearch(OnlineLyrics online, Func<bool> allowed, Action<Action> post, Action<SongSession, string, Arrival> found)
{
    // In secondi. Chi salta velocemente da un brano all'altro non genera richieste; la durata può arrivare dopo il titolo, o mai.
    public double Pause = .7, LengthWait = 5, Longest = 45;
    /// <summary>Dopo un errore di rete si riprova da soli, sempre più di rado, finché il brano è lo stesso.</summary>
    public double[] Retries = [12, 40, 120];

    CancellationTokenSource? _running;
    SongSession? _song;
    LyricSheet? _text;
    bool _quiet;                                          // cerca senza dirlo: il brano ha già un testo, o si sta riprovando dopo un errore

    public SearchState State { get; private set; }
    public string? Problem { get; private set; }
    /// <summary>Vero se dopo un errore di rete riproverà da sola.</summary>
    public bool Retrying => State == SearchState.Failed && _running != null;
    /// <summary>I passi dell'ultima ricerca di questo brano, per capire perché un testo c'è o manca.</summary>
    public SearchNote? Note { get; private set; }

    public void Cancel() { End(SearchState.Off); Note = null; }
    void End(SearchState state, string? problem = null) { _running?.Cancel(); _running = null; _quiet = false; (State, Problem) = (state, problem); }

    /// <summary>Si chiama a ogni giro: se il brano o il suo testo sono cambiati, la ricerca non serve più.</summary>
    public void Check(SongSession? song) { if (_running != null && (song != _song || song?.Lyrics != _text)) Cancel(); }

    /// <param name="asked">Vero se richiesta a mano: vale anche se un testo c'è già, o se prima non si era trovato nulla.</param>
    /// <returns>Falso se la ricerca in rete è spenta: allora non parte nulla, nemmeno a mano.</returns>
    public bool Start(SongSession song, bool asked)
    {
        Cancel();
        if (!allowed()) return false;
        bool has = song.Lyrics.Lines.Length > 0 || song.Lyrics.Unsynced;
        Note = online.Note(song.Track.Key);
        // Un testo già scaricato può migliorare: tempi delle parole che prima non c'erano, o la scelta di una versione precedente della ricerca.
        if (!asked && has && (Note is { Fresh: true } || song.LyricsFile is not { } file || !online.Owns(file) || song.Profile.LyricsPath != null || song.LyricsEdited)) return true;
        (_song, _text, _running, _quiet) = (song, song.Lyrics, new(), !asked && has);
        if (!_quiet) State = SearchState.Searching;
        Run(_running, song, asked ? Arrival.Asked : has ? Arrival.Better : Arrival.Missing);
        return true;
    }

    async void Run(CancellationTokenSource running, SongSession song, Arrival why)
    {
        var stop = running.Token;
        for (int turn = 0; ; turn++)
        {
            (SearchState State, string? Path, string? Problem, SearchNote? Note) result;
            try
            {
                if (song.Track.Duration < 1)
                {
                    // Appena il lettore comunica la durata il brano si riapre e la ricerca ricomincia. Se non lo fa, si smette di aspettare.
                    await Task.Delay(TimeSpan.FromSeconds(LengthWait), stop);
                    result = (SearchState.NoLength, null, null, null);
                }
                else
                {
                    if (why != Arrival.Asked && turn == 0) await Task.Delay(TimeSpan.FromSeconds(why == Arrival.Better ? Pause * 5 : Pause), stop);
                    var work = Task.Run(() => online.Find(song.Track, why == Arrival.Asked, stop), stop);
                    if (await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(Longest), stop)) == work) result = await work;
                    else { stop.ThrowIfCancellationRequested(); result = (SearchState.Failed, null, "LRCLIB non ha risposto in tempo", null); }
                }
            }
            catch (OperationCanceledException) { if (stop.IsCancellationRequested) return; result = (SearchState.Off, null, null, null); }
            catch (Exception error) { result = (SearchState.Failed, null, error.Message, null); }
            bool again = result.State == SearchState.Failed && why != Arrival.Asked && turn < Retries.Length;
            post(() =>
            {
                if (_running != running) return;
                bool wanted = song.Lyrics == _text && allowed();
                if (result.Note != null) Note = result.Note;
                if (wanted && again) { if (why == Arrival.Missing) (State, Problem) = (SearchState.Failed, result.Problem); _quiet = true; return; }
                // Chi ha già un testo non deve sapere che non se n'è trovato uno migliore.
                End(wanted && why != Arrival.Better ? result.State : SearchState.Off, wanted && why != Arrival.Better ? result.Problem : null);
                if (wanted && result.Path != null) found(song, result.Path, why);
            });
            if (!again) return;
            try { await Task.Delay(TimeSpan.FromSeconds(Retries[turn]), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
