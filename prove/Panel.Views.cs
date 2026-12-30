using System.Numerics;
using Strofa.Native;
using Strofa.Studio;
using Strofa.Styles;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>Una fotografia di ogni vista, alle misure e agli ingrandimenti richiesti: servono a guardarle, non a contare.</summary>
sealed unsafe partial class Panel
{
    void Views(string audio)
    {
        _studio.Ui.Calm = true;                           // niente dissolvenze: ogni fotografia mostra una vista sola
        foreach (var (w, h, scale, name) in new[] { (1600, 960, 1f, "1600"), (1366, 705, 1f, "1366"), (1920, 1017, 1f, "1920"), (2560, 1377, 1.25f, "2560-125"), (2560, 1377, 1.5f, "2560-150"), (880, 560, 1f, "minima") })
        {
            Fit(w, h, scale);
            using var target = _app.Gpu.CreateTexture(w, h, Render.Format.Bgra8);
            void Take(string view) { Step(.05); _studio.Dirty = true; _studio.Compose(_app.Frame(_studio.PreviewTime), target.Target); Png.Write(Path.Combine(_photos, $"v-{name}-{view}.png"), _app.Gpu.Read(target), w, h); }
            _studio.Go(Studio.Section.Start); Take("0-inizio");
            if (_app.Song == null) { _studio.Go(Studio.Section.Look); Take("1-senza-brano"); _app.OpenAudio(audio); Step(1.2); _app.Player.Seek(_app.Song!.Lyrics.Lines[4].Start + 1.2); Step(.1); _app.TogglePlay(); Step(.7); }
            _studio.Go(Studio.Section.Look);
            foreach (var part in new[] { "Stile", "Testo", "Copertina", "Sfondo" }) { Click(part); Take("2-" + part.ToLowerInvariant()); }
            _studio.Go(Studio.Section.Editor); Take("3-editor");
            Click("Testo e tempi"); Take("3-editor-tempi"); Click("Aspetto"); 
            _studio.Go(Studio.Section.Library); Click("Brani"); Take("4-brani"); Click("Preset"); Take("4-preset");
            foreach (var page in Enum.GetValues<Page>()) { _studio.Go(page); Take($"5-{(int)page}-{page}".ToLowerInvariant()); }
        }
        _checks.That(true, "Fotografie fatte");
    }
}
