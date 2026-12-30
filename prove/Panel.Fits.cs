using Strofa.Render;
using Strofa.Studio;
using Strofa.Styles;

namespace Strofa.Prove;

/// <summary>Ogni pagina a più grandezze della finestra: nessuna scritta accorciata, nessuna sopra un'altra, nessun comando fuori dalla finestra.</summary>
sealed unsafe partial class Panel
{
    /// <summary>Nomi che non dipendono da Strofa e parole del brano, che nella linea del tempo durano quanto durano: possono essere più lunghi di qualunque posto.</summary>
    bool Foreign(string text) => _app.Song!.Lyrics.Lines.Any(l => l.Text.Contains(text)) || text.Contains("Quasi mattina") || text.Contains("Strofa (brano") || text.Contains(":\\");

    void Fits(string audio, int w, int h, float scale)
    {
        Begin(audio); _studio.Ui.Calm = true;
        Fit(w, h, scale); Step(.1);
        var bad = new SortedSet<string>(); int pages = 0, texts = 0;
        if (Pick(P.Prop) == 0) { _app.Song!.Change(() => { _app.Song.Active.Look.Set(P.Prop, 1); _app.Song.Active.Look.Set(P.WaveWhen, 1); _app.Song.Active.Look.Set(P.OverPlate, 1); }); _app.Refresh(); Step(.1); }
        foreach (var tab in new[] { "Stile", "Testo", "Colori", "Copertina", "Sfondo", "Effetti" })
            foreach (var scope in new[] { "Questo brano", "Tutti i brani" }) { Section(tab); Pick(scope, Role.Radio); Page_($"{tab}, {scope}"); }
        Section("Overlay"); Pick("Questo brano", Role.Radio);
        foreach (var card in OverCards) { Pick(card, Role.Tab); Page_("Overlay, " + card); }
        foreach (var page in Enum.GetValues<Page>()) if (page != Page.Overlay) { _studio.Go(page); Step(); Page_(page.ToString()); }
        Section("Editor avanzato");
        foreach (var level in new[] { "Tutti", "Brano", "Scena", "Frase", "Parola" }) { Pick(level, Role.Radio); Page_("Editor, " + level); }
        Click("Testo e tempi"); Page_("Editor, tempi"); Click("Aspetto");
        foreach (var shelf in new[] { "Brani", "Preset" }) { _studio.Go(Studio.Section.Library); Step(); Click(shelf); Page_(shelf); }
        _checks.That(bad.Count == 0, $"Finestra {w}×{h} al {scale * 100:0}%: {pages} pagine e {texts} scritte, tutte intere e nessuna sopra un'altra{(bad.Count > 0 ? $"; {bad.Count} NO:\n    " + string.Join("\n    ", bad.Take(60)) : "")}");

        void Page_(string where)
        {
            pages++; OpenFolds(); Wheel(200);
            for (int i = 0; i < 40; i++)
            {
                var ui = _studio.Ui; ui.Marks = [];
                Now(out _, out _);
                var marks = ui.Marks; ui.Marks = null; texts += marks.Count;
                foreach (var (text, _, cut) in marks) if (cut && !Foreign(text)) bad.Add($"{where}: accorciata «{text}»");
                for (int a = 0; a < marks.Count; a++)
                    for (int b = a + 1; b < marks.Count; b++)
                    {
                        var (p, q) = (marks[a].Place, marks[b].Place);
                        float across = Math.Min(p.Right, q.Right) - Math.Max(p.X, q.X), down = Math.Min(p.Bottom, q.Bottom) - Math.Max(p.Y, q.Y);
                        if (across > 2 && down > 3 && marks[a].Text != marks[b].Text) bad.Add($"{where}: «{marks[a].Text}» sopra «{marks[b].Text}»");
                    }
                foreach (var node in ui.Nodes) if (node.Role is Role.Button or Role.Check or Role.Radio or Role.Tab && node.Box.W > 0 && (node.Box.X < -1 || node.Box.Right > w + 1)) bad.Add($"{where}: «{node.Name}» esce dalla finestra");
                float before = ui.Offsets.Sum(); Wheel(-4);
                if (ui.Offsets.Sum() == before) break;
            }
        }
    }
}
