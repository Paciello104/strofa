namespace Strofa.Sync;

/// <summary>Quanto può dormire il ciclo principale. Sono solo conti, separati dalle finestre per poterli provare.</summary>
static class Rhythm
{
    public const double Forever = double.MaxValue;

    /// <summary>I secondi da attendere prima del prossimo giro. <see cref="Forever"/>: finché non succede qualcosa.</summary>
    /// <param name="frame">Secondi al prossimo fotogramma concesso dalla frequenza scelta.</param>
    /// <param name="next">Secondi a quando una finestra avrà qualcosa da disegnare; zero o meno se è adesso.</param>
    /// <param name="panel">Lo stesso per il pannello.</param>
    /// <param name="panelHidden">Pannello ridotto a icona o chiuso: ciò che ha da ridisegnare aspetta che torni visibile.</param>
    /// <param name="panelDirty">Il pannello ha qualcosa da ridisegnare.</param>
    /// <param name="watched">Vero se c'è un testo che cambia da solo sotto gli occhi di qualcuno: un avviso, la diagnostica.</param>
    /// <param name="save">Secondi al prossimo salvataggio in sospeso.</param>
    public static double Wait(double frame, double next, double panel, bool panelHidden, bool panelDirty, bool playing, bool watched, double save)
    {
        if (next <= 0 || !panelHidden && (panel <= 0 || panelDirty)) return Math.Max(0, frame);
        // Tra una frase e l'altra si dorme, con un controllo ogni tanto perché la posizione può essere corretta.
        double wait = playing && next < Forever ? Math.Clamp(next, .001, .5) : watched ? .5 : Forever;
        return Math.Min(Math.Min(wait, Math.Max(0, save)), panelHidden ? Forever : panel);
    }
}