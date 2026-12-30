using Strofa.Media;
using Strofa.Native;
using Strofa.Sync;

namespace Strofa.Prove;

/// <summary>
/// Confronta la posizione mostrata dal programma con ciò che esce davvero dalla scheda audio.
/// Il file ha un segnale quasi inudibile a ogni secondo esatto: l'ascolto dell'uscita dice quando è passato, l'orologio deve dire un numero intero.
/// </summary>
static class Sound
{
    /// <summary>Ascolta l'uscita audio del PC e passa ogni blocco con l'istante in cui è uscito.</summary>
    abstract class Listener : IDisposable
    {
        readonly AutoResetEvent _ready = new(false);
        readonly Wasapi _device;
        readonly Thread _thread;
        volatile bool _quit;

        protected int Rate => _device.Rate;

        protected Listener()
        {
            _device = new Wasapi(0, 0, _ready, loopback: true);
            _thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        }

        protected void Start() { _device.Start(); _thread.Start(); }

        protected abstract unsafe void Hear(float* data, int frames, int channels, double at);

        unsafe void Run()
        {
            while (!_quit)
            {
                _ready.WaitOne(20);
                while (_device.TryCapture(out float* data, out int frames, out bool silent, out double at))
                {
                    if (!silent) Hear(data, frames, _device.Channels, at);
                    _device.ReleaseCapture(frames);
                }
            }
        }

        public void Dispose() { _quit = true; _thread.Join(); _device.Dispose(); _ready.Dispose(); }
    }

    /// <summary>
    /// Somma l'ascolto un secondo sopra l'altro, secondo la posizione dichiarata dal programma. Il segnale si rinforza, gli altri suoni del PC
    /// si annullano: il punto in cui compare è l'errore medio dell'orologio, anche con altra musica in sottofondo.
    /// </summary>
    sealed class FoldedListener : Listener
    {
        readonly AudioPlayer _player;
        double[] _sum;

        public FoldedListener(AudioPlayer player) { _player = player; _sum = new double[Rate]; Start(); }

        protected override unsafe void Hear(float* data, int frames, int channels, double at)
        {
            if (!_player.Playing) return;
            double position = _player.PositionAt(at);
            lock (this)
                for (int i = 0; i < frames; i++)
                {
                    double place = position + (double)i / Rate;
                    _sum[(int)((place - Math.Floor(place)) * Rate) % Rate] += data[i * channels];
                }
        }

        /// <summary>Errore in millisecondi e nitidezza: quante volte il picco supera il rumore delle altre posizioni.</summary>
        public (double Error, double Clarity) Take()
        {
            double[] sum;
            lock (this) (sum, _sum) = (_sum, new double[Rate]);
            var shape = new double[(int)(Song.SignalLength * Rate)];
            for (int i = 0; i < shape.Length; i++) shape[i] = Song.Signal((double)i / Rate);
            int reach = Rate / 5, best = 0;
            var match = new double[reach * 2 + 1];
            for (int lag = -reach; lag <= reach; lag++)
            {
                double total = 0;
                for (int i = 0; i < shape.Length; i++) total += shape[i] * sum[(i + lag + Rate) % Rate];
                match[lag + reach] = total;
                if (Math.Abs(total) > Math.Abs(match[best])) best = lag + reach;
            }
            double noise = Math.Sqrt(match.Where((_, i) => Math.Abs(i - best) > shape.Length).Average(m => m * m));
            return ((best - reach) * 1000.0 / Rate, Math.Abs(match[best]) / Math.Max(noise, 1e-12));
        }
    }

    public static int Precision(string wav)
    {
        var checks = new Checks();
        using var player = new AudioPlayer(() => { });
        using var listener = new FoldedListener(player);

        Phase("riproduzione", () => player.Open(wav));
        double held = 0;
        player.SetPlaying(false);
        Thread.Sleep(300);
        held = player.PositionAt(Qpc.Now);
        int wakes = player.Wakes;
        Thread.Sleep(700);
        checks.That(player.Wakes - wakes <= 1, $"pausa: il thread dell'audio dorme ({player.Wakes - wakes} risvegli in 0,7 s)");
        checks.That(Math.Abs(player.PositionAt(Qpc.Now) - held) < 1e-9, $"pausa: posizione ferma a {held:0.000} s");
        Phase("ripresa", () => player.SetPlaying(true));
        Phase("salto avanti", () => player.Seek(41.37));
        Phase("salto indietro", () => player.Seek(3.61));
        Phase("cambio brano", () => player.Open(wav));

        // Molti spostamenti ravvicinati, come trascinando un cursore: conta solo l'ultimo.
        Phase("venti salti di fila", () => { for (int i = 0; i < 20; i++) { player.Seek(5 + i * 1.7); Thread.Sleep(15); } });

        player.Seek(player.Track!.Duration - 1.2);
        Thread.Sleep(1900);
        checks.That(!player.Playing && Math.Abs(player.PositionAt(Qpc.Now) - player.Track.Duration) < .01, "fine del file: fermo sulla durata");
        checks.That(player.Problem == null, "nessun errore del dispositivo audio " + player.Problem);
        return checks.Result();

        void Phase(string name, Action action)
        {
            double start = Qpc.Now;
            action();
            double asked = Qpc.Now, first = player.PositionAt(asked);
            // Ripartenza: quanto passa prima che la posizione ricominci ad avanzare.
            while (Qpc.Now - asked < 1 && !(player.Playing && player.PositionAt(Qpc.Now) > first + .002)) Thread.Sleep(1);
            double restart = (Qpc.Now - start) * 1000;
            listener.Take();
            Thread.Sleep(7000);
            var (error, clarity) = listener.Take();
            checks.That(clarity >= 6 && Math.Abs(error) < 20, $"{name}: errore {error:+0.00;-0.00;0.00} ms, nitidezza {clarity:0.0}{(clarity < 6 ? " (coperto da altri suoni: prova non valida)" : "")}, ripartenza {restart:0} ms");
        }
    }

    public static int Drift(string wav, double minutes)
    {
        var checks = new Checks();
        using var player = new AudioPlayer(() => { });
        player.Open(wav);
        Thread.Sleep(500);
        using var listener = new FoldedListener(player);
        double start = Qpc.Now, step = Math.Min(60, minutes * 60 / 4);
        var errors = new List<double>();
        int unclear = 0;
        while (Qpc.Now - start < minutes * 60 - 1)
        {
            Thread.Sleep((int)(step * 1000));
            var (error, clarity) = listener.Take();
            if (clarity < 6) unclear++; else errors.Add(error);
            Console.WriteLine($"{(Qpc.Now - start) / 60:0.00} min: posizione {player.PositionAt(Qpc.Now):0.00} s, errore {error:+0.00;-0.00;0.00} ms, nitidezza {clarity:0.0}{(clarity < 6 ? " (coperto da altri suoni, scartato)" : "")}");
        }
        checks.That(errors.Count > unclear * 9, $"tratti validi {errors.Count}, scartati {unclear}");
        checks.That(errors.Count > 1 && errors.All(e => Math.Abs(e) < 20) && Math.Abs(errors[^1] - errors[0]) < 5,
            $"deriva in {minutes:0.#} minuti: {(errors.Count > 1 ? errors[^1] - errors[0] : double.NaN):+0.00;-0.00;0.00} ms, errore massimo {errors.DefaultIfEmpty(double.NaN).Max(Math.Abs):0.00} ms");
        return checks.Result();
    }
}