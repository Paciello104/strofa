// Tutti gli shader del programma. Colori in sRGB, uscita con alfa premoltiplicato.

cbuffer Frame : register(b0)
{
    float2 Size;        // pixel della superficie di destinazione
    float  Time;        // secondi nel brano: a parità di istante, stesso fotogramma
    float  Seed;
    float3 Base;        float Grain;
    float3 LightA;      float Vignette;
    float3 LightB;      float Shadow;       // ombra scura sotto il testo, per l'uso sopra altre immagini
    float3 Dust;        float DustScale;
    float3 Tint;        float LinearAlpha;  // Tint: colore della luce emessa dal testo. LinearAlpha: vedi encode()
    float2 Camera;      float Backdrop;     float BackLight;
    float  BackTime;    float BackScale;    float BackBlur;   float Paper;     // Paper: 1 se il fondo è chiaro
    float  Bolt;        float Bloom;        float PhotoLight; float Gradient;  // Bolt: numero del fulmine, e nei decimali la sua luce
    float2 Tilt;        float Mirror;       float MirrorAlpha;                 // Mirror: ordinata dello specchio, 0 nessuno
    float4 Audio;       // x: battito, y: bassi, z: alti, w: livello
    float4 FxA;         // x: aberrazione, y: nastro, z: glitch, w: liquido
    float4 FxB;         // x: profondità di campo, y: lampo, z: riflesso lente, w: 1 se il fondo è opaco
    float4 PropBox;     // x,y: centro in pixel, z: mezzo lato in pixel, w: angolo di rotazione del disco
    float4 PropFx;      // x: tipo, y: inclinazione 3D, z: riflessi, w: avanzamento del brano 0-1
    float4 PropLook;    // x: rotazione nel piano, y: opacità, z: angoli arrotondati, w: ordinata della barra di avanzamento, 0 nessuna
    float4 PropLight;   // x: ombra, y: bagliore, z: riflesso sotto l'oggetto, w: 1 mentre si disegna quel riflesso
    float4 PropSize;    // x,y: mezza misura dell'oggetto rispetto al mezzo lato, z: 1 se i riflessi hanno i colori della copertina invece dell'arcobaleno
    float4 Picture;     // copertina. x: proporzione dell'immagine, y: 1 se c'è, z: livelli di riduzione
    float4 Photo;       // foto di sottofondo, che può essere la copertina: come sopra. w: movimento
    float4 Air;         // x: 1 se c'è un vetro bagnato, y: riduzione della superficie dello sfondo, z: intensità del movimento della foto, w: livelli di riduzione dello sfondo
    float4 LayerA;      // livello in corso. x: tipo (componendo il fondo: quanto scurirlo per far vedere le luci), y: intensità, z: opacità, w: profondità
    float4 LayerB;      // x: tempo, già moltiplicato per la velocità, y: direzione, z: dimensione, w: densità (particelle: numero del livello)
    float4 LayerC;      // colore scelto dall'utente; w: 1 se c'è
    float4 WaveBox;     // onde. x,y: centro in pixel, z,w: mezza misura in pixel
    float4 WaveFx;      // x: forma, y: opacità, z: quota centrale occupata dalla copertina (se negativa dal titolo, che resta libero), w: reazione al suono
    float4 WaveMore;    // x: movimento, y: intensità, z: limite della luce, 0 se non c'è, w: quanto il cerchio segue un oggetto quadrato
    float4 WaveHole;    // dove le onde lasciano leggere titolo e artista: centro e mezza misura, in frazioni del riquadro. Mezza misura negativa: nessun posto
    float4 Area;        // dove stanno copertina, testo e onde se non occupano tutta l'immagine. x,y: scala meno uno, z,w: spostamento. Zero: tutta
    float4 Printed;     // x: come è stampata la foto, y: quanto si nota, z: alone della pellicola, w: quanto si staccano luci e ombre della foto
    float4 Urban;       // x: palazzi e finestre accese, negativo: sole e stelle più vivi del solito (nella barra audio: come si dispongono i colori), y: finestra calda, z: copertina riflessa nel vetro, w: luce della scena sulla copertina
    float4 Rhythm;      // x: colpo del tempo, y: quanto suona forte, z: battute passate, w: quanto la camera si è spostata lungo la città
    float4 Plate;       // ciò che nell'overlay sta dietro al testo. x,y: centro in pixel, z,w: mezza misura
    float4 PlateFx;     // x: 1 velo, 2 pannello, 3 fascia, y: opacità, z: raggio degli angoli in pixel, w: bordo luminoso
    float4 PlateTone;   // colore; w: quanto sfuma, in pixel, ai bordi il velo e ai lati la fascia
    float4 Edge;        // scritte dell'overlay. x: spessore del contorno, y: quanto è lontana l'ombra, tutti e due in mezze altezze di lettera, z: quanto è nitida, w: 1 se le scritte sono scure, e allora ombra e contorno sono chiari
    float4 Hits[2];     // da quanti secondi sono arrivati gli ultimi otto colpi, dal più recente. In LayerB.y quanti ne sono arrivati in tutto
    float4 Heard[96];   // il suono appena passato, dal più recente. x: bassi, y: medi, z: alti, w: insieme
};

struct Item
{
    float4 box;         // centro e metà lato, in pixel
    float4 uv;          // angoli nella tavola dei caratteri
    float4 turn;        // matrice 2x2: rotazione e scala
    float4 lit;         // colore acceso
    float4 unlit;       // colore spento
    float4 fx;          // x: riempimento 0-1, y: morbidezza, z: fuori fuoco, w: alone
    float4 clip;        // x,y: limiti verticali in pixel; z,w: tratto della parola coperto da questo quadrilatero
    float4 more;        // x,y: quanta strada fa mentre l'otturatore è aperto, nei pixel della parola; z: spessore del contorno per la parte non cantata; w: 1 se è un rettangolo pieno
};

StructuredBuffer<Item> Items : register(t0);
Texture2D Sheet : register(t1);
Texture2D Halo  : register(t2);
Texture2D Field : register(t3);
Texture2D Art   : register(t4);
Texture2D Scene : register(t5);
Texture2D Wall  : register(t6);
Texture2D Veil  : register(t7);     // livelli morbidi (nebbia, nuvole, luce), disegnati piccoli
Texture2D Glow  : register(t9);     // bagliore e orlo della pellicola, disegnati piccoli
Texture2D Pane  : register(t8);     // gocce sul vetro
SamplerState Linear : register(s0);

static const float Pi = 3.14159265;

// Dalla zona riservata a copertina, testo e onde all'immagine intera.
float4 placed(float4 p) { return float4(p.xy * (1 + Area.xy) + Area.zw * p.w, p.zw); }

float hash(float2 p)
{
    float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float luminance(float3 c) { return dot(pow(abs(c), 2.2), float3(.2126, .7152, .0722)); }

// Tetto morbido alla luminosità: il testo colorato resta sempre almeno 4,5 volte più chiaro del fondo.
// Solo chi alza la luminosità oltre il valore normale alza anche il tetto.
float3 tame(float3 c)
{
    if (Paper > 0) return saturate(c);
    float light = max(luminance(c), 1e-5), ceiling = .052 * max(1, BackLight);
    return c * pow(ceiling * (1 - exp(-light / ceiling)) / light, 1 / 2.2);
}

// OBS fonde le sorgenti in luce lineare: senza questa correzione i bordi delle lettere risultano scuri.
float4 encode(float4 c) { c.rgb *= pow(max(c.a, 1e-4), 1 / 2.2 - 1); return c; }

// ---------------------------------------------------------------- fondo

struct Full { float4 pos : SV_Position; float2 uv : TEXCOORD0; };

Full FullVS(uint v : SV_VertexID)
{
    Full o;
    o.uv = float2((v << 1) & 2, v & 2);
    o.pos = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return o;
}

float noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * f * (f * (f * 6 - 15) + 10);
    return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
}

// Lo stesso rumore, con quanto cresce lungo x: per sapere quanto è ripido un profilo senza calcolarlo due volte.
float2 noiseSlope(float2 p)
{
    float2 i = floor(p), f = frac(p), u = f * f * f * (f * (f * 6 - 15) + 10);
    float left = lerp(hash(i), hash(i + float2(0, 1)), u.y), right = lerp(hash(i + float2(1, 0)), hash(i + float2(1, 1)), u.y);
    return float2(lerp(left, right, u.x), (right - left) * 30 * f.x * f.x * (f.x * (f.x - 2) + 1));
}

float fbm(float2 p)
{
    float sum = noise(p) * .64;
    sum += noise(p * 2.03 + 17.1) * .26;
    return sum + noise(p * 4.11 + 5.7) * .10;
}

float2 rotate(float2 p, float a) { float s = sin(a), c = cos(a); return float2(p.x * c - p.y * s, p.x * s + p.y * c); }

// Lettura morbida a qualsiasi riduzione: le copertine dei lettori sono piccole, e ingrandite mostrerebbero i quadretti.
float4 soften(Texture2D map, float2 q, float4 image, float lod)
{
    lod = clamp(lod, 0, image.z);
    float2 size = max(1, exp2(image.z - lod) * (image.x > 1 ? float2(1, 1 / image.x) : float2(image.x, 1)));
    float2 p = q * size - .5, f = frac(p), i = p - f, a = 1 - f;
    float2 w0 = a * a * a / 6, w1 = 2 / 3.0 - f * f * (1 - f * .5), w3 = f * f * f / 6, g0 = w0 + w1, g1 = 1 - g0;
    float2 from = (i - .5 + w1 / g0) / size, to = (i + 1.5 + w3 / g1) / size;
    return lerp(lerp(map.SampleLevel(Linear, to, lod), map.SampleLevel(Linear, float2(from.x, to.y), lod), g0.x),
                lerp(map.SampleLevel(Linear, float2(to.x, from.y), lod), map.SampleLevel(Linear, from, lod), g0.x), g0.y);
}

// Lettura nitida di un'immagine ingrandita: passa per i suoi punti invece di arrotondarli, senza quadretti e senza sfocare.
float3 crisp(Texture2D map, float2 q, float4 image)
{
    float2 size = exp2(image.z) * (image.x > 1 ? float2(1, 1 / image.x) : float2(image.x, 1)), p = q * size, c = floor(p - .5) + .5, f = p - c;
    float2 w0 = f * (-.5 + f * (1 - .5 * f)), w1 = 1 + f * f * (-2.5 + 1.5 * f), w2 = f * (.5 + f * (2 - 1.5 * f)), w3 = f * f * (-.5 + .5 * f), w12 = w1 + w2;
    float2 a = (c - 1) / size, b = (c + w2 / w12) / size, d = (c + 2) / size;
    float4 s = float4(map.SampleLevel(Linear, b, 0).rgb, 1) * w12.x * w12.y
        + float4(map.SampleLevel(Linear, float2(a.x, b.y), 0).rgb, 1) * w0.x * w12.y + float4(map.SampleLevel(Linear, float2(d.x, b.y), 0).rgb, 1) * w3.x * w12.y
        + float4(map.SampleLevel(Linear, float2(b.x, a.y), 0).rgb, 1) * w12.x * w0.y + float4(map.SampleLevel(Linear, float2(b.x, d.y), 0).rgb, 1) * w12.x * w3.y;
    return max(0, s.rgb / s.a);
}

// Un'immagine a qualsiasi misura e sfocatura: nitida se si può, morbida se lo si chiede. dense: quante riduzioni servono perché non brulichi.
float3 seen(Texture2D map, float2 q, float4 image, float dense, float blur)
{
    float lod = max(blur, dense);
    [branch] if (blur < .02) { [branch] if (dense > 0) return map.SampleLevel(Linear, q, dense).rgb; else return crisp(map, q, image); }
    float3 soft = soften(map, q, image, lod).rgb;
    [branch] if (blur < .5 && dense < .5) soft = lerp(crisp(map, q, image), soft, smoothstep(0, .5, blur));
    return soft;
}

// Rumore che toglie i gradini alle sfumature: più o meno un livello, con la forma che l'occhio nota meno.
float3 dither(float2 at, float levels)
{
    at += floor(Time * 24) * float2(37.0, 17.0) % 512;
    float3 u = frac(52.9829189 * frac(dot(at, float2(.06711056, .00583715)) + float3(0, .0837, .1713))) * 2 - 1;
    return sign(u) * (1 - sqrt(max(0, 1 - abs(u)))) / levels;
}

float granular(float2 p)
{
    float2 shift = floor(Time * 24) * float2(37.0, 17.0) % 512, i, f; float sum = 0;
    for (int k = 0; k < 2; k++)
    {
        i = floor(p); f = p - i; f = f * f * (3 - 2 * f); i += shift + k * 61.7;
        sum += lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y) - .5;
        p = float2(p.x * .8 - p.y * .6, p.x * .6 + p.y * .8) * 1.7;
    }
    return sum;
}

// ---------------------------------------------------------------- preparazione delle immagini
// Si fa una volta sola per immagine. LayerA: passaggio, quantità, misura dell'immagine di partenza.

float luma(float3 c) { return dot(c, float3(.3, .59, .11)); }
float3 dot3(int2 p) { return Scene.Load(int3(clamp(p, 0, int2(LayerA.zw) - 1), 0)).rgb; }

float4 RefinePS(Full i) : SV_Target
{
    int way = (int)LayerA.x;
    int2 at = int2(i.pos.xy);
    float3 c = 0;
    [branch] if (way == 0)
    {
        // I quadretti di una compressione forte sono differenze piccole tra vicini: si mediano solo quelle, i contorni restano.
        // Il colore, che la compressione conserva a metà risoluzione, si media di più: lo tiene al suo posto la luminosità, che è precisa.
        float3 own = dot3(at); float weight = 0, light = luma(own), lit = 0, tone = 0; float3 hue = 0;
        for (int y = -3; y <= 3; y++) for (int x = -3; x <= 3; x++)
        {
            float3 s = dot3(at + int2(x, y)); float l = luma(s), d = l - light, far = x * x + y * y, near = exp(-far * .24 - d * d * 1500), wide = exp(-far * .10 - d * d * 260 - dot(s - own, s - own) * 26);
            lit += l * near; weight += near; hue += (s - l) * wide; tone += wide;
        }
        c = lit / weight + hue / tone;
    }
    else if (way == 1)
    {
        // Ingrandimento che segue i contorni: lungo un bordo il filtro si allunga, di traverso resta stretto. Così una linea obliqua non diventa una scala.
        float2 p = i.uv * LayerA.zw - .5, f = frac(p); int2 o = int2(floor(p));
        float3 s[16]; float l[16];
        for (int k = 0; k < 16; k++) { s[k] = dot3(o + int2(k % 4, k / 4) - 1); l[k] = luma(s[k]); }
        float3 tensor = 0;
        for (int j = 0; j < 4; j++)
        {
            int n = 5 + j % 2 + 4 * (j / 2);
            float2 g = float2(l[n + 1] - l[n - 1], l[n + 4] - l[n - 4]) * .5, w = float2(j % 2 ? f.x : 1 - f.x, j / 2 ? f.y : 1 - f.y);
            tensor += float3(g.x * g.x, g.x * g.y, g.y * g.y) * w.x * w.y;
        }
        float spread = tensor.x + tensor.z, lean = sqrt((tensor.x - tensor.z) * (tensor.x - tensor.z) + 4 * tensor.y * tensor.y);
        float angle = .5 * atan2(2 * tensor.y, tensor.x - tensor.z), edge = lean / (spread + 1e-6) * smoothstep(.0002, .004, spread);
        float2 across = float2(cos(angle), sin(angle)), size = float2(1 + .12 * edge, 1 - .42 * edge);
        float3 low = 1, high = 0; float weight = 0;
        for (int m = 0; m < 16; m++)
        {
            float2 d = float2(m % 4, m / 4) - 1 - f; d = float2(dot(d, across), dot(d, float2(-across.y, across.x))) * size;
            float r = min(length(d), 2), w = r < 1e-4 ? 1 : sin(Pi * r) * sin(Pi * r * .5) / (Pi * Pi * r * r * .5);
            c += s[m] * w; weight += w;
            [flatten] if (m == 5 || m == 6 || m == 9 || m == 10) { low = min(low, s[m]); high = max(high, s[m]); }
        }
        // Nessun alone: il punto nuovo resta tra quelli che lo circondano.
        c = clamp(c / weight, low, high);
    }
    else if (way == 2)
    {
        c = dot3(at);
        [branch] if (LayerA.y > 0)
        {
            float3 n = dot3(at + int2(0, -1)), e = dot3(at + int2(1, 0)), w = dot3(at + int2(-1, 0)), z = dot3(at + int2(0, 1));
            c = clamp(c + (c - (n + e + w + z) * .25) * LayerA.y * 2, min(c, min(min(n, e), min(w, z))), max(c, max(max(n, e), max(w, z))));
        }
    }
    else c = lerp(crisp(Art, i.uv, Picture), dot3(at), LayerA.y);
    return float4(saturate(c + dither(i.pos.xy, 1023) * .5), 1);
}

// Quantità delle due luci in un punto. Calcolato a bassa risoluzione: sono solo sfumature larghe.
float2 aurora(float2 p, float t)
{
    float2 warp = float2(fbm(p * 1.2 + float2(t, Seed)), fbm(p * 1.2 + float2(Seed + 9.2, -t * .8)));
    float cloud = fbm(p * 1.05 + warp * 1.35 + float2(-t * .5, t * .35) + Seed * 1.7);
    float veil = fbm(p * .75 - warp * 1.2 + Seed * 3.1 + t * .3);
    // Una fascia luminosa bassa e inclinata tiene insieme la scena; il resto resta scuro per il testo.
    float axis = p.y - .30 + p.x * .16 * sin(Seed * 5) + (warp.x - .5) * .45;
    float band = exp(-axis * axis * 9);
    float a = smoothstep(.36, .86, cloud) * (.22 + .78 * band) * .95 + band * band * .10;
    float b = smoothstep(.42, .88, veil) * (.30 + .45 * exp(-(p.y + .34) * (p.y + .34) * 7)) + band * band * .06;
    return float2(a, b);
}

float2 sweep(float2 p, float t)
{
    float2 one = float2(sin(t * 1.1 + Seed), cos(t * .8 + Seed * 2)) * float2(.65, .32), two = float2(cos(t * .9 + Seed * 3), sin(t * 1.3 + Seed)) * float2(.7, .35);
    float bend = noise(p * .9 + t * .5 + Seed) - .5;
    return float2(exp(-dot(p - one, p - one) * (1.7 + bend)), exp(-dot(p - two, p - two) * (1.9 - bend))) * float2(.85, .75);
}

float2 rays(float2 p, float t)
{
    float2 from = p - float2(.35 * sin(Seed * 7), -.78);
    float angle = atan2(from.x, from.y), far = length(from);
    float beams = noise(float2(angle * 5 + t * .8, Seed)) * .6 + noise(float2(angle * 13 - t * 1.3, Seed + 4)) * .4;
    float haze = noise(p * 2 + float2(t, -t * .6)) * .4 + .6;
    float fall = exp(-far * 1.15);
    return float2(smoothstep(.42, .85, beams) * fall * haze * 2.1, fall * .55 + smoothstep(.5, .9, 1 - beams) * fall * .3);
}

float2 waves(float2 p, float t)
{
    float2 sum = 0;
    for (int k = 0; k < 5; k++)
    {
        float y = -.18 + k * .15 + sin(p.x * (1.6 + k * .35) + t * (1.4 + k * .3) + Seed * (k + 1)) * (.07 + .012 * k) * (1 + Audio.y * .8) + (noise(float2(p.x * 1.2 + t, k + Seed)) - .5) * .12;
        float below = smoothstep(0, .012, p.y - y), crest = exp(-abs(p.y - y) * 26);
        sum = lerp(sum, float2(k % 2 == 0, k % 2 == 1) * (.16 + .07 * k), below) + float2(crest, crest * .6) * .22;
    }
    return sum;
}

// Copie enormi e sfocate della copertina che ruotano una sull'altra: restano solo i suoi colori, sempre in movimento.
float3 fluid(float2 p, float t)
{
    float2 bend = float2(fbm(p * .9 + float2(t * 1.3, Seed)), fbm(p * .9 + float2(Seed + 7, -t * 1.1))) - .5;
    p += bend * 1.1;
    float3 sum = 0; float total = 0;
    for (int k = 0; k < 4; k++)
    {
        float turn = t * (.9 + .35 * k) * (k % 2 == 0 ? 1 : -1) + Seed * (k + 1) * 1.7;
        float2 q = rotate(p, turn) * (.34 - .05 * k) + .5 + .20 * float2(sin(t * (1.1 + .2 * k) + k * 2.1), cos(t * (.8 + .3 * k) + k * 4.4));
        q = 1 - abs(frac(q * .5) * 2 - 1);                      // specchiata ai bordi: nessuna giuntura
        float3 c = Picture.y > .5 ? soften(Art, q, Picture, Picture.z - 3).rgb : lerp(LightA, LightB, smoothstep(.2, .8, q.x)) + Tint * .35 * smoothstep(.6, 1, q.y);
        float w = .12 + pow(noise(p * (1.1 + .3 * k) + k * 13.7 + t * .8), 3) * 2.2;
        sum += c * w; total += w;
    }
    sum /= total;
    float grey = dot(sum, float3(.3, .59, .11));
    return max(0, lerp(grey, sum, 1.45)) * 1.15 + Base * .3;
}

float3 clouds(float2 p, float t)
{
    float2 q = float2(p.x * 1.25 - t * .55, p.y * 2.1);
    float2 bend = float2(fbm(q * .8 + t * .25), fbm(q * .8 + 5.2 - t * .2));
    float here = fbm(q + bend * .9 + Seed), toward = fbm(q + bend * .9 + Seed + float2(.10, -.20));
    float fine = fbm(q * 3.1 + bend * 1.6 - t * .3) - .5;
    float body = smoothstep(.38, .62, here + fine * .22), light = saturate((here - toward) * 3.2 + .38 + fine * .8);
    float3 high = Base * 1.4 + LightA * lerp(.10, .55, saturate(p.y + .5)) + LightB * .30 * saturate(p.y + .1);
    float3 cloud = lerp(LightA * .30 + Base, lerp(LightB, Tint, .55) * .95, light * light);
    return lerp(high, cloud, body * .9);
}

float3 fire(float2 p, float t)
{
    float height = .5 - p.y;                                    // 0 in basso
    float2 q = float2(p.x * 3.4, p.y * 1.7 + t * 1.15);
    float n = fbm(q + (fbm(q * 1.4 + float2(Seed, t * .5)) - .5) * .8) * .78 + fbm(q * 2.7 + float2(Seed, t * .9)) * .22;
    float f = saturate(n * 1.75 - height * 1.55 - .16);
    f *= f;
    return Base + LightA * (f * 2.2 + .25 * exp(-height * 3.2)) + LightB * f * f * 2 + Tint * f * f * f * 3;
}

// Fondi fatti solo di sfumature larghe: si disegnano molto piccoli. Il tetto alla luminosità si applica dopo, in BackPS.
float4 FieldPS(Full i) : SV_Target
{
    float2 p = ((i.uv - .5) * float2(Size.x / Size.y, 1) + Camera * .35) / BackScale;
    float t = BackTime * .045;
    int kind = (int)Backdrop;
    [branch] if (kind == 9 || kind >= 12)
    {
        float3 c = kind == 9 ? fluid(p, t) : kind == 12 ? clouds(p, t) : fire(p, BackTime * .45);
        if (Paper > 0) return float4(lerp(saturate(c), Base, .62), 0);
        return float4(c * BackLight * (1 + Audio.x * .22 + Audio.y * .12), 0);
    }
    float2 light = kind == 1 ? sweep(p, t) : kind == 2 ? float2(.10, .06) * (1 - dot(i.uv - .5, i.uv - .5) * 2) : kind == 3 ? rays(p, t) : kind == 5 ? waves(p, t)
        : kind == 4 ? float2(exp(-pow(p.y * 6 - .4, 2)) * .9, saturate(-p.y) * .5) : kind == 6 ? sweep(p, t * .8) * .7 : aurora(p, t);
    light *= BackLight * (1 + Audio.x * .30 + Audio.y * .18);
    if (Paper > 0) return float4(lerp(lerp(Base, LightA, saturate(light.x * 1.1)), LightB, saturate(light.y * .9)), 0);
    return float4(Base + LightA * light.x + LightB * light.y, 0);
}

// Copertina originale generata da colori e seed: si usa quando l'utente non ha dato un'immagine.
float3 generated(float2 uv)
{
    float2 p = uv - .5;
    float angle = Seed * 2.1, axis = dot(p, float2(cos(angle), sin(angle)));
    float3 c = lerp(LightA, LightB, saturate(axis + .5)) * (Paper > 0 ? 1 : 1.15) + .04;
    float2 o = float2(cos(Seed * 3), sin(Seed * 4)) * .16;
    float ring = length(p - o), stripes = step(.5, frac(ring * 11 + .25));
    c = lerp(c, Dust, smoothstep(.302, .298, ring) * (.35 + .5 * stripes));
    c = lerp(c, Tint, smoothstep(.092, .088, length(p + o * 1.1)));
    return c * (.86 + .14 * noise(uv * 90));
}

static float Fine = 0;                  // riduzione che evita il brulichio quando la copertina è disegnata piccola

float3 artwork(float2 uv, float blur)
{
    [branch] if (Picture.y < .5) return generated(uv);
    float2 fit = Picture.x > 1 ? float2(1 / Picture.x, 1) : float2(1, Picture.x), at = (uv - .5) * fit + .5;        // ritaglio quadrato al centro
    return seen(Art, at, Picture, Fine, blur * Picture.z);
}

// ---------------------------------------------------------------- foto e video

// Dal fondo alle luci passando per la tinta principale: una stampa a due inchiostri.
float3 inks(float l)
{
    float3 mid = LightA * 1.35 + .02, high = lerp(Tint, 1, .38);
    return l < .46 ? lerp(Base, mid, l / .46) : lerp(mid, high, (l - .46) / .54);
}

// Come è stampata la foto. at: il punto sullo schermo, con l'altezza uguale a uno.
float3 printed(float3 c, float2 at)
{
    int kind = (int)Printed.x;
    float l = dot(saturate(c), float3(.30, .59, .11));
    float3 made = c;
    if (kind == 1) made = inks(smoothstep(.02, .94, l));
    else if (kind == 2) made = lerp(l, l * l * (3 - 2 * l), .75);
    else if (kind == 3)
    {
        // Retino a 24 gradi, come nelle stampe a un colore. Sotto ai punti resta un'ombra della foto: altrimenti nei volti si perderebbe la forma.
        const float Rows = 150;
        float2 cell = float2(at.x * .9135 - at.y * .4067, at.x * .4067 + at.y * .9135) * Rows;
        float tone = smoothstep(.03, .92, l), soft = Rows * Air.y / Size.y * .9, r = sqrt(tone) * .74;
        float dot_ = 1 - smoothstep(r - soft, r + soft, length(frac(cell) - .5));
        made = lerp(lerp(Base, inks(tone * .62), .62), inks(.30 + .70 * tone), dot_);
    }
    else if (kind == 4)
    {
        // Carta assorbente: i neri non sono mai neri, i colori si spengono, le fibre si vedono.
        float fibre = noise(at * float2(900, 260)) * .5 + noise(at * float2(210, 760) + 31) * .5 - .5, patch_ = fbm(at * 5 + 3) - .5;
        made = lerp(c, l, .42);
        made = (made * .80 + .075) * (1 + fibre * .16 + patch_ * .22) * float3(1.02, 1, .955);
    }
    else if (kind == 5)
    {
        // Pellicola vecchia: ombre che prendono la seconda tinta, luci appena calde, contrasto morbido.
        made = lerp(l, c, .80);
        made = lerp(made, made * made * (3 - 2 * made), .45) * float3(1.04, 1, .93) + LightB * .30 * (1 - l) * (1 - l) + .02;
    }
    else if (kind == 6)
    {
        float hard = smoothstep(.16, .74, l);
        made = lerp(hard, c * hard / max(l, .06), .34);
    }
    return lerp(c, made, Printed.y);
}

// La foto riempie lo schermo e si muove senza mai scoprire i bordi.
float3 wall(float2 uv)
{
    int move = (int)Photo.w;
    float force = Air.z, soft = min(force, 1), t = BackTime, view = Size.x / Size.y, ratio = Photo.x, zoom = .96 / max(BackScale, 1), shade = 1;
    // Oltre il 100% la foto si avvicina: solo così ha spazio per muoversi di più senza scoprire i bordi.
    if (move > 0 && move < 4) zoom *= 1 - .22 * (force - soft);
    float2 fit = ratio > view ? float2(view / ratio, 1) : float2(1, ratio / view), c = uv - .5, slide = 0;
    if (move == 1) { zoom *= 1 - .20 * force * (.5 - .5 * cos(t * .16 + Seed)); slide = float2(sin(t * .09 + Seed * 2), cos(t * .075 + Seed)) * .55 * soft; }
    else if (move == 2) { zoom *= .90; slide = float2(sin(t * .13 + Seed), cos(t * .11 + Seed * 1.7)) * soft; }
    else if (move == 3) { zoom *= .90; slide = float2(sin(t * .10 + Seed), cos(t * .08 + Seed)) * .35 * soft; }
    else if (move == 4)
    {
        // La parte bassa diventa acqua: riflette la foto, con onde più larghe vicino a chi guarda.
        float shore = .17, deep = c.y - shore;
        if (deep > 0)
        {
            float z = .16 / (deep + .035), near = saturate(deep * 3), ripple = noise(float2(c.x * z * 5 + t * .25, z * 7 - t * 1.4)) - .5, swell = sin(z * 5.5 - t * 1.2 + ripple * 4);
            c.x += (ripple * .05 + swell * .008) * (.25 + near) * force;
            c.y = shore - deep * .92 + (ripple * .16 + swell * .03) * near * force * .6;
            shade = lerp(.88, .50, near) * (1 + swell * ripple * .5 * force);
        }
        shade *= 1 + .35 * exp(-abs(deep) * 90);
    }
    else if (move == 5) zoom *= .90;
    float2 q = .5 + c * fit * zoom + slide * (1 - fit * zoom) * .5 + Camera * .5;
    [branch] if (move == 3)
    {
        // Profondità stimata: ciò che è in basso o più chiaro si considera più vicino e si sposta di più.
        float2 eye = float2(sin(t * .42 + Seed), .6 * cos(t * .33 + Seed)) * .045 * force, at = q;
        for (int k = 0; k < 2; k++) at = q + eye * (.55 * uv.y + .75 * dot(soften(Wall, at, Photo, Photo.z - 4).rgb, .333) - .55);
        q = at;
    }
    if (move == 5) q += (float2(fbm(c * 3.2 + float2(t * .14, Seed)), fbm(c.yx * 3.2 + float2(9, -t * .12))) - .5) * .085 * force;

    // Quanti punti della foto cadono in un pixel: sotto uno la foto è ingrandita.
    float dense = log2(fit.x * zoom * exp2(Photo.z) * min(1, ratio) / Size.x * Air.y), lod = BackBlur * max(0, Photo.z - 2);
    float3 image;
    image = seen(Wall, q, Photo, dense, lod);
    [branch] if (Printed.x > 0) image = printed(image, uv * float2(view, 1));
    // Luce che si sposta: illumina una zona alla volta e lascia più scuro il resto.
    float2 lamp = (uv - .5 - float2(.42 * sin(t * .21 + Seed * 2), .26 * cos(t * .17 + Seed))) * float2(view, 1);
    float glow = exp(-dot(lamp, lamp) * 3.2), ray = exp(-pow(lamp.x * .6 + lamp.y * .8, 2) * 9) * .5;
    float3 lit = lerp(1, .42 + (glow * 1.25 + ray) * lerp(1, Tint * 1.25, .45), PhotoLight);
    // Una foto chiara si scurisce tutta insieme, come con un diaframma più chiuso: il solo tetto di tame() ne appiattirebbe le luci.
    float3 mean = Wall.SampleLevel(Linear, .5, Photo.z).rgb;
    if (Printed.x > 0 && Printed.x != 3) mean = lerp(mean, printed(mean, .3), .7);
    float bright = max(luminance(mean), 1e-3);
    return image * lit * shade * (Paper > 0 ? 1 : pow(min(1, .052 * max(1, BackLight) * .62 / (bright * .64 * BackLight * BackLight)), 1 / 2.2));
}

// Al posto della foto, finché non ce n'è una: gli stessi colori e lo stesso disegno della copertina generata, fuori fuoco e in lento movimento.
float3 hazy(float2 uv)
{
    float2 p = (uv - .5) * float2(Size.x / Size.y, 1) * .62 + Camera * .3, o = float2(cos(Seed * 3), sin(Seed * 4)) * .16;
    float t = BackTime * .11, axis = dot(p, float2(cos(Seed * 2.1), sin(Seed * 2.1)));
    float3 c = lerp(LightA, LightB, smoothstep(-.42, .42, axis + .10 * sin(t + Seed)));
    float2 a = p - o - float2(sin(t), cos(t * .8)) * .05, b = p + o * 1.6 - float2(cos(t * .7), sin(t * .9)) * .07;
    c = lerp(c, Dust, .34 * exp(-dot(a, a) * 9));
    return lerp(c, Tint, .30 * exp(-dot(b, b) * 26));
}

float4 PhotoPS(Full i) : SV_Target
{
    float3 c;
    [branch] if (Photo.y > .5) c = wall(i.uv); else c = lerp(Base + LightA * .25, hazy(i.uv), .55);
    if (Paper > 0) return float4(lerp(saturate(c), Base, .72), 0);
    c *= .8 * BackLight;
    // Esposizione: dove la foto è chiara in media si abbassa tutta, e non solo le luci. Altrimenti il tetto di luminosità renderebbe un sole chiaro quanto ciò che ha attorno.
    // Chi ha alzato la luminosità dello sfondo la vuole così: più è alta, meno si abbassa.
    [branch] if (Photo.y > .5 && Printed.w > 0)
    {
        float3 mean = Wall.SampleLevel(Linear, .5, Photo.z).rgb * .8 * BackLight + 1e-3;
        float usual = luminance(mean), ceiling = .052 * max(1, BackLight);
        c *= lerp(1, pow(min(1, .4 * pow(max(1, BackLight), 1.5) * ceiling / usual), 1 / 2.2), Printed.w);
        // Una luce pallida abbassata tanto sembrerebbe grigia, o del colore opposto a ciò che ha attorno: prende la tinta d'insieme, come attraverso la foschia. I colori decisi restano i loro.
        float light = max(luminance(c), 1e-5), lost = 1 - ceiling * (1 - exp(-light / ceiling)) / light, high = max(c.r, max(c.g, c.b)), vivid = (high - min(c.r, min(c.g, c.b))) / max(high, 1e-3);
        c = lerp(c, mean * pow(light / usual, 1 / 2.2), .75 * lost * (1 - vivid) * Printed.w);
    }
    return float4(c * (1 + Audio.x * .15), 0);
}

// ---------------------------------------------------------------- paesaggi
// Coordinate: p.x al centro, p.y negativa in alto, un'unità è l'altezza dello schermo.
// Il quarto valore è la "luce viva" (sole, stelle, riflessi): può superare il tetto del fondo perché occupa pochi punti.

// Cielo sopra il mare, letto anche in basso come riflesso. p.y: 0 all'orizzonte, negativo in alto.
float3 heaven(float2 p, float lamp)
{
    float up = max(0, -p.y), near = length(float2(p.x - lamp, up - .15)), veil = fbm(float2(p.x * 1.3 + BackTime * .012 + Seed, up * 5 - Seed));
    float3 c = Base * .9 + LightA * (.10 + .62 * exp(-up * 4.6)) + LightB * (.42 * exp(-up * 9) + .30 * exp(-near * 3.2));
    c += lerp(LightB, Tint, .6) * smoothstep(.48, .80, veil) * exp(-up * 2.2) * (.16 + .34 * exp(-near * 2.6));
    return c + Tint * .34 * exp(-near * 7);
}

float4 sea(float2 p, float t)
{
    float level = -.06 + .003 * sin(t * .4), lamp = .46 * sin(Seed * 3.3), deep = p.y - level;
    if (deep <= 0)
    {
        float veil = fbm(float2(p.x * 1.6 + t * .012 + Seed, deep * 7 + Seed));
        return float4(heaven(float2(p.x, deep), lamp), smoothstep(.046, .043, length(float2(p.x - lamp, deep + .15))) * lerp(1, .45, smoothstep(.45, .75, veil)));
    }
    // Piano dell'acqua in prospettiva: le onde si infittiscono verso l'orizzonte e lì si spianano per non sfarfallare.
    float z = .11 / (deep + .0035), foot = z * z * 9 / Size.y * Air.y * BackScale, wide = 1.3, tall = .5, height = 0;
    float2 at = float2(p.x * z * 9, z * 9 - t * .55), slope = 0;
    for (int k = 0; k < 10; k++)
    {
        float2 way; sincos(.3 + 1.15 * sin(k * 2.4), way.x, way.y);
        float phase = dot(way, at) * wide + t * sqrt(wide) * 1.25 + k * 1.9, crest = exp(sin(phase) - 1), lean = crest * cos(phase), keep = tall * exp(-pow(foot * wide * 1.2, 2));
        slope += way * lean * keep; height += crest * keep; at += way * lean * tall * .32;
        wide *= 1.62; tall *= .81;
    }
    float far = exp(-deep * 7), bright = pow(1 - saturate(deep * 1.5), 2);
    float3 sky = heaven(float2(p.x + slope.x * .05 * (1 - far), -deep * (.75 + .25 * far) - .02 - slope.y * .10 * (1 - far)), lamp);
    float3 c = lerp(Base * .55 + LightA * .15 + LightB * .05 * height, sky, saturate(.30 + .60 * bright + slope.y * .32));
    c *= 1 + slope.y * .55 * (1 - far);
    c += (LightA * .5 + .10) * smoothstep(1.15, 1.9, height) * saturate(deep * 2.4) * .7;
    // Scia sotto il sole o la luna: tanti riflessi separati, fitti all'orizzonte e larghi verso chi guarda.
    float path = exp(-pow((p.x - lamp + slope.x * .04) / (.030 + deep * .34), 2)), spark = smoothstep(.06, .50, slope.y + far * .16);
    return float4(c + Tint * path * .16, path * spark * (.50 + .45 * far));
}

// Luci lontane fuori fuoco.
float4 city(float2 p, float t)
{
    float3 c = Base + LightA * .22 * exp(-pow((p.y - .16) * 3, 2)) + LightB * .10 * exp(-pow((p.y + .1) * 2.4, 2));
    for (int k = 0; k < 4; k++)
    {
        float scale = 2.6 + k * 1.5;
        float2 g = p * scale + float2(Seed * 7 + k * 3.1 + t * .02 * (k - 1.4), k * 1.7 + Seed), id = floor(g), f = frac(g) - .5;
        float a = hash(id + k * 17.0), b = hash(id * 1.7 + 5 + k), d = hash(id + 91 + k), h = hash(id * 2.3 + 40 + k);
        float2 from = f - (float2(a, b) - .5) * .46;
        float r = .15 + .11 * d, l = length(from), disc = smoothstep(r, r * .95, l) * (.5 + .5 * smoothstep(r * .5, r * .95, l));
        float middle = (id.y + .5 - k * 1.7 - Seed) / scale, on = step(.40, h) * (.70 + .30 * sin(t * (.3 + a * .8) + b * 40)) * exp(-pow((middle - .10) * 2.7, 2));
        c += (d < .38 ? LightA * 1.1 : d < .72 ? LightB * 1.1 : Tint * .85) * disc * on * (.42 + .30 * b);
    }
    return float4(c, 0);
}

// ---- Città a strati, vista da una finestra: più è vicina una cosa, più scorre quando la camera si sposta. Tutta fuori fuoco, perché a fuoco c'è il vetro.

static const float Shore = .205;                                // dove finiscono i palazzi e comincia l'acqua che li riflette
float3 pure(float3 c) { return c / max(max(c.r, max(c.g, c.b)), .06); }

// Un punto di luce fuori fuoco: un disco pieno con l'orlo un po' più chiaro, come lo rende un obiettivo.
float disk(float2 d, float r, float soft) { float l = length(d) / r; return smoothstep(1 + soft, 1 - soft, l) * (.66 + .34 * l * l); }

// Il colore di una luce della città: quasi tutte fredde, alcune magenta, poche bianche.
float3 lamp(float h) { return h < .42 ? lerp(pure(LightB), 1, .10) : h < .74 ? lerp(pure(LightA), 1, .06) : h < .88 ? pure(Tint) : lerp(pure(LightB), 1, .62); }

// Vero o falso, ma senza scatti: ogni luce ha i suoi turni, lunghi, e cambia in un paio di secondi.
float turn(float2 id, float t, float share)
{
    float own = hash(id + 3.7), at = t / (24 + 46 * own) + own * 9, n = floor(at);
    return lerp(smoothstep(share + .03, share - .03, hash(id + n * 7.3)), smoothstep(share + .03, share - .03, hash(id + (n + 1) * 7.3)), smoothstep(.94, 1, at - n));
}

float4 metro(float2 p, float t)
{
    // y verso il basso. Sotto la riva si guarda la stessa città capovolta, allungata e mossa dall'acqua.
    float under_ = max(p.y - Shore, 0), wet = step(1e-5, under_), share = Urban.x, walk = Rhythm.w, soft = .0035;
    float2 q = p;
    [branch] if (wet > 0)
    {
        float swell = noise(float2(p.x * 5, p.y * 38 - t * .22)) + .5 * noise(float2(p.x * 13 + 7, p.y * 90 - t * .4)) - .75;
        q = float2(p.x + swell * (.004 + under_ * .085), Shore - under_ * .60 + swell * (.004 + under_ * .11));
        soft = .010 + under_ * .05;
    }
    float up = max(Shore - q.y, 0);
    float3 violet = LightA, cold = LightB;
    // Quando le luci sono poche stanno attorno alla casa: la città si accende da lì, un quartiere dopo l'altro, e si spegne tornando lì.
    float away_h = length(float2(q.x + walk * .72 + Camera.x * .52 + .318, (up - .12) * .7)), all_ = share;
    share *= lerp(1, smoothstep(0, 1, all_ * 2.3 - away_h * 1.25), .82 * saturate(Urban.y * 4));

    // Cielo: buio in alto, chiarore dei quartieri lontani in basso, nuvole basse che lo raccolgono.
    float cloud = fbm(float2(q.x * 1.15 + t * .004 + walk * .12 + Seed, up * 2.6 - t * .0015));
    float glow = exp(-up * 4.2), left = exp(-pow((q.x + .52 + walk * .15) * 1.9, 2)), right = exp(-pow((q.x - .46 + walk * .15) * 2.1, 2));
    float3 c = Base * (.55 + .35 * glow) + (violet * (.10 + .50 * right) + cold * (.08 + .46 * left)) * glow * (.35 + .65 * all_) + lerp(cold, violet, saturate(q.x * .9 + .5)) * smoothstep(.42, .85, cloud) * exp(-up * 1.9) * (.10 + .20 * all_);
    float light = 0;

    for (int k = 0; k < 4; k++)
    {
        float near = k / 3.0, dens = lerp(10.5, 3.1, near), blur = soft + lerp(.0025, .0065, near), side = abs(q.x);
        float x = (q.x + walk * lerp(.16, 1, near) + Camera.x * lerp(.05, .75, near)) * dens + k * 17.3 + Seed, id = floor(x), f = x - id;
        float a = hash(float2(id, k * 7.1 + 1)), b = hash(float2(id, k * 7.1 + 2)), h = hash(float2(id, k * 7.1 + 3));
        // Al centro la città si apre, ai lati i palazzi vicini la chiudono.
        float tall = lerp(.115, .17, near) + lerp(.17, .30, near) * a * a, open_ = k < 2 ? 1 : k == 2 ? lerp(.46, 1.25, smoothstep(.10, .62, side)) : 1.55 * smoothstep(.30, .84, side);
        tall *= open_;
        float low = .02 + .13 * b, high = .98 - .13 * h, slim = lerp(low, high, .30 + .1 * h), broad = lerp(low, high, .74), peak = tall * (1.14 + .30 * h) * step(.45, b);
        float e = blur * dens, walls = smoothstep(low - e, low + e, f) * smoothstep(high + e, high - e, f), top = max(tall, 0);
        float tower = smoothstep(slim - e, slim + e, f) * smoothstep(broad + e, broad - e, f);
        float mass = max(walls * smoothstep(top + blur, top - blur, up), tower * smoothstep(peak + blur, peak - blur, up));
        // La foschia sta tra uno strato e l'altro: i palazzi lontani hanno quasi il colore del cielo, quelli vicini sono sagome.
        float3 air = Base * .55 + (lerp(cold, violet, saturate(q.x * .8 + .5)) * .30 + violet * .05) * exp(-up * 3.2) * (.4 + .6 * all_), wall = lerp(air, Base * .32, .30 + .62 * near);
        wall += lerp(cold, violet, step(.5, h)) * .10 * (1 - near) * smoothstep(.30, 0, up) * share;
        c = lerp(c, wall, mass);
        light *= 1 - mass;

        // Finestre: a gruppi di piani, grandi un punto sui palazzi lontani e un disco su quelli vicini.
        float cols = floor(lerp(4, 6.99, b) * lerp(1, 1.75, near)), rows = lerp(76, 33, near), inner = (f - low) / max(high - low, .01);
        float2 w = float2(inner * cols, up * rows), cell = floor(w), g = w - cell - .5;
        float2 own = cell + float2(id * 31 + k * 101, k * 57), size = float2((high - low) / cols / dens, 1 / rows);
        float floor_ = hash(float2(id * 5 + k, floor(cell.y / 3))), lit = turn(own, t, share * lerp(.80, .42, near) * (.40 + 1.1 * floor_));
        float2 off = (float2(hash(own + 11), hash(own + 23)) - .5) * .22;
        float some = hash(own + 41), r = min(size.x, size.y) * lerp(.24, .46, some * some), spot = disk((g - off) * size, r, min(1, .22 + soft * 9));
        float inside = mass * step(0, inner) * step(inner, 1) * step(up, max(top, peak) - .3 / rows) * lit * spot, tone = hash(own + 67);
        float beat = 1 + (tone > .82 ? Rhythm.x * .9 : tone < .16 ? Rhythm.y * .8 : 0);
        float3 color = lamp(frac(tone * 3 + h * .35));
        inside *= .16 + 1.05 * tone * tone + .22 * some;
        c += color * inside * lerp(.62, .72, near) * beat;
        light += inside * lerp(.42, .40, near) * beat;

        // Insegne verticali: barre di luce senza scritte, con il loro alone nella foschia.
        [branch] if (k > 0 && k < 3 && h > .50 && a > .25)
        {
            float2 z = float2((f - lerp(low + .10, high - .10, step(.5, b))) / dens, up - top * .56);
            float long_ = top * .24, wide = lerp(.0045, .0085, near), body = smoothstep(wide + blur * 1.3, wide - blur * .4, abs(z.x)) * smoothstep(long_ + blur, long_ - blur, abs(z.y));
            float mark = .62 + .38 * smoothstep(.35, .5, noise(float2(id * 9, up * 130))), away_ = length(float2(z.x, max(abs(z.y) - long_, 0)));
            float on = turn(float2(id + 71, k), t, share * 1.15) * (1 + Rhythm.y * .5);
            float3 neon = b < .5 ? pure(LightA) : h > .78 ? pure(Tint) : pure(LightB);
            c += neon * on * (body * mark * .9 + exp(-away_ * 34) * .20 + exp(-away_ * 9) * .07);
            light += body * mark * on * .55;
        }
        // Luci di segnalazione in cima alle torri.
        [branch] if (k < 3 && b > .45)
        {
            float2 z = float2((f - lerp(slim, broad, .5)) / dens, up - peak - .012);
            float beam = exp(-dot(z, z) * 26000 / (1 + soft * 90)) * (.35 + .65 * pow(.5 + .5 * sin(t * (.9 + .5 * a) + h * 40), 3)) * smoothstep(0, .2, share);
            c += pure(LightA) * beam * .8; light += beam * .35;
        }

        // Ai piedi delle torri lontane, le luci di tutta la città: migliaia di punti che si perdono nella foschia.
        [branch] if (k < 2 && up < .16)
        {
            float many = k == 0 ? 120 : 78; float2 g2 = float2(x / dens * many, up * many * 1.25), id2 = floor(g2), z = g2 - id2 - .5;
            float e1 = hash(id2 + k * 41 + 5), e2 = hash(id2 * 1.7 + 13 + k), on = turn(id2 + 300 + k * 50, t, share * .85 * exp(-up * 13) * (.45 + noise(float2(id2.x * .11, k * 9)) ));
            float dot_ = disk(z - (float2(e1, e2) - .5) * .4, .16 + .15 * e2, min(1, .5 + soft * 12)) * on * (.35 + .65 * e1);
            c += lamp(frac(e1 * 7 + e2)) * dot_ * .85; light += dot_ * .50;
        }

        [branch] if (k == 2 && Urban.y > 0)
        {
            // La casa: più bassa delle torri, con una sola finestra accesa. È l'unica luce calda della città.
            float2 z = float2(q.x + walk * .72 + Camera.x * .52 + .300, up - .118);
            float house = smoothstep(.082 + blur, .082 - blur, abs(z.x)) * smoothstep(.044 + blur, .044 - blur, z.y) + smoothstep(.030 + blur, .030 - blur, abs(z.x - .04)) * smoothstep(.066 + blur, .066 - blur, z.y);
            c = lerp(c, Base * .42 + lerp(cold, violet, .5) * .03, saturate(house)); light *= 1 - saturate(house);
            float2 pane = abs(float2(z.x + .018, z.y - .004)) - float2(.0135, .0165);
            float window_ = smoothstep(blur * 1.1, -blur * .7, max(pane.x, pane.y)), bar = 1 - .42 * smoothstep(.0042, .0008, abs(z.x + .018)), far = length(max(pane, 0));
            float3 warm = float3(1, .74, .40);
            c += warm * Urban.y * (window_ * bar * 1.15 + exp(-far * 58) * .30 + exp(-far * 15) * .13);
            light += Urban.y * (window_ * bar * .92 + exp(-far * 60) * .10);
        }
    }

    // Traffico su un viadotto, attenuato: scie corte che vanno nei due sensi.
    for (int j = 0; j < 2; j++)
    {
        float way = j * 2 - 1, y = up - .030 - .010 * j - .012 * sin(q.x * 1.7 + 1), s = (q.x + walk * .5) * 7.5 - way * t * (.17 + .05 * j) + j * 4.4, id = floor(s), there = step(hash(float2(id, j + 81)), .20 + .55 * share);
        float2 z = float2((s - id - .5 + way * .1) / 7.5, y);
        float car = exp(-pow(z.y / (.0034 + soft * .4), 2)) * smoothstep(.05, 0, abs(z.x)) * there * smoothstep(0, .25, share);
        c += (j == 0 ? pure(LightA) : lerp(pure(LightB), 1, .5)) * car * .42; light += car * .16;
    }

    // Lampioni e vetrine vicine alla riva: dischi grandi, pochi, che danno la profondità.
    for (int m = 0; m < 3; m++)
    {
        float scale = 6.6 - m * 1.5, deep = .5 + m * .25;
        float2 g = float2((q.x + walk * deep * 1.25 + Camera.x * deep) * scale + m * 5.7 + Seed, (up + .02) * scale * 1.5 + m * 3.3), id = floor(g), z = g - id - .5;
        float a = hash(id + m * 19.1), b = hash(id * 1.7 + 5 + m), d = hash(id + 91 + m), height = (id.y + .5 - m * 3.3) / (scale * 1.5);
        float r = (.06 + .10 * d * d) / scale, on = turn(id + 200 + m * 31, t, share * .46) * smoothstep(.10, .60, all_) * exp(-pow(max(height - .02, 0) * 5.2, 2));
        float spot = disk((z - (float2(a, b) - .5) * .42) / float2(scale, scale * 1.5), r, min(1, .07 + soft * 7)) * on;
        float3 color = lamp(frac(d * 5 + a) * .82);
        c += color * spot * (.20 + .34 * b) * (1 + (b > .6 ? Rhythm.x * .5 : 0)); light += spot * (.06 + .24 * b * b);
    }
    // L'acqua restituisce meno di quello che riceve, e meno ancora vicino a chi guarda.
    float back = 1 - .30 * smoothstep(0, .05, under_) - .56 * smoothstep(0, .36, under_), quay = 1 - .50 * smoothstep(.011, .001, abs(p.y - Shore));
    return float4((c * back + wet * Base * .15) * quay, saturate(light * back * quay));
}

// Stelle: al massimo una per cella, con un lieve tremolio.
float stars(float2 p, float scale, float some, float t)
{
    float2 g = p * scale, id = floor(g), f = frac(g) - .5;
    float a = hash(id), b = hash(id + 17.3), c = hash(id * 1.3 + 41);
    float2 d = f - (float2(a, b) - .5) * .7;
    float big = pow(c, 9), r = lerp(.036, .085, big) * scale / 34;
    return step(1 - some, hash(id + 77.7)) * exp(-dot(d, d) / (r * r)) * lerp(.30, 1.1, big) * (.72 + .28 * sin(t * (.8 + 2.4 * a) + b * 40));
}

// Profilo di una catena di monti: altezza sopra la base, tra 0 e 1. Le creste nascono dal rumore ripiegato su se stesso.
float ridge(float x)
{
    float sum = 0, size = .62, sharp = 1;
    for (int k = 0; k < 5; k++)
    {
        float n = 1 - abs(noise(float2(x, k * 7.3 + .5)) * 2 - 1);
        sum += n * size * sharp; sharp = saturate(n * 1.3);
        x = x * 2.13 + 3.1; size *= .44;
    }
    return sum * .78;
}

// Una fila di abeti. p.y verso l'alto, 0 alla base; restituisce 1 dentro la sagoma.
float pines(float2 p, float row, float soft)
{
    float inside = 0;
    for (int j = 0; j < 2; j++)
    {
        float x = p.x + j * .5 + row * 3.7, id = floor(x), a = hash(float2(id, row + j * 7)), b = hash(float2(id + 31, row + j)), f = frac(x) - .5 - (a - .5) * .34;
        float tall = .85 + 1.05 * b, h = p.y / tall, tiers = frac(h * (11 + 6 * a) + a);
        float wide = max((1 - h) * (.17 + .07 * a) * lerp(1, .52, tiers) * (1 + .18 * (hash(float2(floor(p.y * 38), id)) - .5)), .014 * step(h, .1));
        inside = max(inside, smoothstep(soft, -soft, abs(f) - wide) * step(h, 1));
    }
    return inside * step(0, p.y) + step(p.y, 0);
}

// Tende d'aurora: raggi verticali che salgono da linee ondulate. x: parte bassa, y: parte alta.
float2 curtains(float2 p, float t)
{
    float2 sum = 0;
    for (int k = 0; k < 3; k++)
    {
        float x = p.x * (1 + .22 * k) + k * 2.7 + Seed, fold = fbm(float2(x * 1.1 + t * .030, k * 5 + t * .012));
        float up = .10 - .15 * k + .46 * (fold - .5) + .028 * sin(x * 6 + fold * 11 + t * .16) - p.y;
        // Dove la tenda si piega i raggi si infittiscono: per questo la loro ascissa segue la piega.
        float beams = (.35 + .65 * noise(float2(x * 17 + fold * 34, t * .20 + k * 3))) * (.70 + .30 * noise(float2(x * 52 + fold * 90, t * .35)));
        float fall = lerp(6.2, 2.4, noise(float2(x * 7 + fold * 16, k + 4 + t * .06))), wide = smoothstep(.22, .72, noise(float2(x * 1.5 - t * .04, k + 9)));
        float a = smoothstep(-.12, .08, up) * exp(-max(up, 0) * fall) * beams * wide * 1.35;
        sum += a * float2(saturate(1 - up * 2.4), saturate(up * 2.6));
    }
    return sum;
}

float4 sunset(float2 p, float t)
{
    float level = .20, lamp = .34 * sin(Seed * 3.3), up = level - p.y, high = max(up, 0);
    float2 s = float2(p.x - lamp, up - .085);
    float near = length(s), live = smoothstep(.0835, .080, near);
    float3 c = Base * .8 + LightA * (.14 + .62 * exp(-high * 2.7)) + LightB * (.80 * exp(-high * 6) + .50 * exp(-near * 3.2)) + Tint * .42 * exp(-near * 7);
    float2 q = float2(p.x * 1.15 - t * .010, high * 5.2 + t * .003) + Seed;
    float n = fbm(q + fbm(q * 1.7) * .5), under = fbm(q + fbm(q * 1.7) * .5 + float2(.03, -.24)), body = smoothstep(.47, .70, n) * smoothstep(.03, .20, up);
    c = lerp(c, LightA * .30 + Base * .6 + (LightB * .85 + Tint * .40) * saturate((n - under) * 3.4 + .40) * (.30 + .95 * exp(-near * 2)), body * .86);
    live *= 1 - body * .9;
    for (int k = 0; k < 3; k++)
    {
        float edge = level - .015 + k * .075 - (.15 - .035 * k) * fbm(float2(p.x * (1.2 + k * .8) + k * 9 + Seed * 3, k + .5)), on = smoothstep(-.0022, .0022, p.y - edge);
        c = lerp(c, lerp(LightA * .34 + LightB * .20, Base * .55, (k + .6) / 2.6) + Tint * .10 * exp(-abs(p.y - edge) * 60) * exp(-abs(p.x - lamp) * 2.4), on);
        live *= 1 - on;
    }
    return float4(c, live);
}

float4 night(float2 p, float t)
{
    // Il cielo gira piano attorno a un punto sotto l'orizzonte, come in una ripresa accelerata.
    float2 q = rotate(p - float2(.25, 1.1), t * .0028) + float2(Seed, 1.1), moon = float2(.52 * sin(Seed * 2.7 + 1), -.25);
    float axis = dot(q - float2(Seed, 0), normalize(float2(.62, .78))) + .28, dust = fbm(q * 2.4 + 3), band = exp(-axis * axis * 13), lane = smoothstep(.42, .62, fbm(q * 4.6 + 11));
    float3 c = Base * .9 + LightA * (.07 + .34 * saturate(p.y + .45)) + (LightA * .42 + LightB * .46 * dust) * band * smoothstep(.28, .78, dust) * (1 - lane * .65);
    float live = stars(q, 26, .42, t) + stars(q + 5, 44, .30 + .45 * band, t) * .8 + stars(q + 9, 70, .55 * band, t) * .55;
    float far = length(p - moon), disc = smoothstep(.052, .0495, far), bite = smoothstep(.050, .053, length(p - moon - float2(.021, -.010)));
    c += (LightB * .5 + Tint * .30) * exp(-far * 6.5) * .9;
    live = lerp(live, bite * (.78 + .22 * noise((p - moon) * 60)), disc);
    float veil = smoothstep(.50, .82, fbm(float2(p.x * 1.2 - t * .008, p.y * 3.6 + Seed)));
    c = lerp(c, LightA * .32 + LightB * .16 + Base * .4, veil * .45); live *= 1 - veil * .75;
    for (int k = 0; k < 2; k++)
    {
        float hill = .40 + k * .055 - .10 * fbm(float2(p.x * (1.1 + k) + k * 5 + Seed, 2)), scale = 11 - k * 4.5, on = pines(float2(p.x * scale, (hill - p.y) * scale * .62), k + 1, .02 * scale / 11);
        c = lerp(c, lerp(LightA * .16 + Base * .7, Base * .35, k), on); live *= 1 - on;
    }
    return float4(c, live);
}

float4 borealis(float2 p, float t)
{
    // Sotto la riva l'acqua ripete il cielo, un po' più scura e mossa.
    float shore = .24, deep = p.y - shore, dim = 1;
    if (deep > 0) { p.y = shore - deep * .85; p.x += (noise(float2(p.x * 9, deep * 46 - t * .7)) - .5) * .035 * (.3 + deep * 4); dim = .52; }
    float2 light = curtains(p + float2(0, .02), t);
    float3 c = Base * .85 + LightA * .10 * saturate(p.y + .6) + (lerp(LightA, Tint, .35) * light.x * 1.30 + LightB * light.y * 1.05);
    float live = (stars(p + Seed, 28, .45, t) + stars(p + Seed + 4, 52, .30, t) * .7) * saturate(1 - dot(light, 1.4));
    float edge = shore - .24 * ridge(p.x * 1.3 + Seed * 2), on = smoothstep(-.0022, .0022, p.y - edge), snow = saturate((shore - p.y) * 5 - .30);
    c = lerp(c, Base * .55 + (LightA * .20 + Tint * .05) * snow, on);
    return float4(c * dim + (deep > 0 ? Base * .10 : 0), live * (1 - on) * (deep > 0 ? .25 : 1));
}

float4 space(float2 p, float t)
{
    float2 q = rotate(p, t * .004) + float2(t * .0035 + Seed, Seed * .7), bend = float2(fbm(q * 1.5), fbm(q * 1.5 + 8.3));
    float a = fbm(q * 1.35 + bend * 1.7), b = fbm(q * 2.1 - bend * 1.3 + 4), dark = smoothstep(.35, .72, fbm(q * 3.1 + bend * 2.4 + 13));
    float3 c = Base * .6 + LightA * pow(saturate(a * 1.55 - .30), 2) * 1.15 + LightB * pow(saturate(b * 1.6 - .42), 2) * 1.25 + Tint * .30 * pow(saturate(a * b * 3.2 - .45), 2);
    c *= 1 - .62 * dark;
    float live = stars(q, 22, .35, t) + stars(q * 1.02 + 3 + t * .0012, 40, .42, t) * .8 + stars(q * 1.05 + 7 + t * .002, 66, .40, t) * .5;
    // Un pianeta in un angolo, illuminato di lato, con la sua atmosfera.
    float side = sin(Seed * 9) < 0 ? -1 : 1;
    float2 d = (p - float2(.66 * side, .30)) / .27;
    float r = length(d);
    c += lerp(LightB, Tint, .4) * exp(-max(r - 1, 0) * 9) * saturate(.55 - d.x * side * .7 - d.y * .4) * .8 * step(1, r);
    if (r < 1.02)
    {
        float3 n = float3(d, sqrt(saturate(1 - r * r)));
        float2 turned = rotate(n.xy, .35);
        float belts = fbm(float2(turned.x / (n.z + .35) * .5 + t * .012, turned.y * 5.5 + fbm(turned * 3 + t * .01) * .7)), sun = saturate(dot(n, normalize(float3(-.72 * side, -.48, .30))));
        float3 ball = lerp(LightA, LightB, belts) * (.15 + 1.1 * sun) * (.65 + .5 * belts) + Tint * pow(1 - n.z, 3) * sun * .9;
        float on = smoothstep(1.004, .992, r);
        c = lerp(c, ball * (.05 + sun) + Base * .25, on); live *= 1 - on;
    }
    return float4(c, live);
}

float4 forest(float2 p, float t)
{
    float lamp = .30 * sin(Seed * 2.3), drift = t * .004;
    float3 fog = LightA * .55 + LightB * .35 + Tint * .10, c = lerp(Base * .7 + LightA * .22, fog, saturate(.55 - length((p - float2(lamp, -.12)) * float2(.75, 1)) * .8));
    c += (LightB * .6 + Tint * .5) * exp(-length(p - float2(lamp, -.16)) * 4.2) * .7;
    for (int k = 0; k < 5; k++)
    {
        // Dal fondo in avanti: abeti più grandi e più scuri, con la nebbia che si infila tra una fila e l'altra.
        float scale = 7.5 / (1 + k * .72), ground = .16 + k * .085 - .05 * noise(float2(p.x * 1.5 + k * 4, k)), near = k / 4.0;
        float on = pines(float2((p.x + drift * (1 + k)) * scale + Camera.x * k * 3, (ground - p.y) * scale * .52), k + Seed, .012 * scale / (1 + k) + .004);
        c = lerp(c, lerp(fog * .62, Base * .32 + LightA * .03, pow(near, .7)), on);
        float mist = smoothstep(.20, .0, abs(p.y - ground + .03) - .02 * k) * fbm(float2(p.x * 2.2 - t * (.02 + .012 * k) + k * 7, p.y * 5 + k));
        c = lerp(c, fog, mist * (1 - near * .75) * .85);
    }
    float2 from = p - float2(lamp * 1.6, -.78);
    float turn = atan2(from.x, from.y), beams = noise(float2(turn * 6 + t * .04, Seed)) * .65 + noise(float2(turn * 14 - t * .06, 4)) * .35;
    return float4(c + (Tint * .4 + LightB * .6) * smoothstep(.35, .95, beams) * smoothstep(.10, .55, length(from)) * exp(-length(from) * 1.3) * .40, 0);
}

float4 mountains(float2 p, float t)
{
    float lamp = .42 * sin(Seed * 3.1), near = length(p - float2(lamp, -.14));
    float3 sky = Base * .8 + LightA * (.16 + .45 * saturate(p.y + .45)) + LightB * (.55 * exp(-near * 2.7) + .22 * saturate(p.y + .30)) + Tint * .35 * exp(-near * 7), c = sky;
    float live = smoothstep(.040, .0375, near), veil = smoothstep(.50, .78, fbm(float2(p.x * 1.3 - t * .010, p.y * 5 + Seed)));
    c = lerp(c, LightB * .55 + Tint * .22 + LightA * .2, veil * .38 * saturate(.35 - p.y)); live *= 1 - veil * .8;
    // Dalla catena più vicina alla più lontana: dove una copre l'altra, quella dietro non si calcola.
    float3 front = 0;
    float left = 1;
    for (int k = 4; k >= 0 && left > .01; k--)
    {
        float depth = k / 4.0, x = p.x * (1.5 + .30 * k) + k * 3.3 + Seed * 2 + Camera.x * k * .6, foot = .07 + .115 * k, tall = lerp(.34, .30, depth), toward = clamp((p.x - lamp) * 4, -1, 1);
        float edge = foot - tall * ridge(x), on = smoothstep(-.0022, .0022, p.y - edge), below = p.y - edge;
        [branch] if (on > 0)
        {
            // Il versante verso la luce è più chiaro. Scendendo, il confine tra i due si sposta e si frastaglia come i costoni di una parete.
            float rock = fbm(float2(x * 6 + below * 8, below * 13)), fine = noise(float2(x * 60 + below * 40, below * 90)), along = x + (rock - .5) * .30 * saturate(below * 6) - below * .5 * toward;
            float slope = ridge(along + .03) - ridge(along - .03), face = smoothstep(.15, .85, .5 + slope * 7 * toward + (rock - .5) * .9 + (fine - .5) * .25);
            float3 side = lerp(Base * .50 + LightA * .24, LightB * .50 + LightA * .38 + Tint * .14, face * saturate(1.15 - below * 3.0));
            side += (LightB * .25 + Tint * .30) * smoothstep(.15, .02, below + (rock - .5) * .20) * (.25 + .75 * face) * (1 - depth * .6);       // neve vicino alle cime
            float3 mass = lerp(lerp(LightA * .45 + LightB * .32 + Base * .3, side, .25 + .75 * depth), Base * .30, depth * depth * .82);
            float fog = saturate(below * 5.5 - .15) * (.55 + .6 * fbm(float2(p.x * 1.8 - t * (.015 + .01 * k) + k * 5, p.y * 4)));
            front += left * on * lerp(mass, LightA * .50 + LightB * .36 + Tint * .06, saturate(fog) * (1 - depth) * .95);
            left *= 1 - on;
        }
    }
    c = front + c * left; live *= left;
    return float4(c, live);
}

// Luogo irreale: un piano a riquadri senza fine, nuvole morbide, sfere sospese e un arco acceso in lontananza.
float4 dream(float2 p, float t)
{
    float level = .07, deep = p.y - level, high = max(-deep, 0), arch = .30 * sin(Seed * 4.1 + 1);
    float2 q = float2(p.x * .95 - t * .008, high * 2.3) + Seed;
    float n = fbm(q + fbm(q * 1.5 + t * .01) * .75), under = fbm(q + fbm(q * 1.5 + t * .01) * .75 + float2(.06, -.18)), puff = smoothstep(.40, .60, n);
    float3 c = lerp(LightB * .62 + Tint * .16, LightA * .52 + Base * .6, saturate(high * 1.7));
    c = lerp(c, lerp(LightA * .62 + LightB * .22, lerp(LightB, Tint, .55) * .98, saturate((n - under) * 3 + .48)), puff * .88);
    float2 door = float2(p.x - arch, p.y - level);
    float frame = max(abs(door.x) - .045, max(door.y, -door.y - .11)), top = length(door + float2(0, .11)) - .045, open = min(frame, top);
    float glow = exp(-max(open, 0) * 13), live = 0;
    if (deep > 0)
    {
        float z = .14 / (deep + .006), wide = z * z * 6 / Size.y * Air.y;
        float2 g = float2(p.x * z * 3.4, z * 3.4 + t * .05);
        float tiles = sin(g.x * Pi) * sin(g.y * Pi), check = smoothstep(-wide - .02, wide + .02, tiles);
        float3 floor_ = lerp(LightA * .42 + Base * .5, LightB * .55 + Tint * .14, lerp(.5, check, exp(-wide * 2.2)));
        // Il pavimento lucido ripete il cielo e la luce dell'arco.
        float path = exp(-pow((p.x - arch) / (.05 + deep * .55), 2)) * exp(-deep * 3.4);
        c = lerp(floor_ * (.55 + .45 * exp(-deep * 3)), LightB * .60 + Tint * .22, exp(-deep * 11) * .85) + Tint * path * .55;
    }
    else { c += (Tint * .55 + LightB * .3) * glow * .75; live = smoothstep(.0018, -.0018, open) * .82; }
    for (int k = 0; k < 4; k++)
    {
        float a = hash(float2(k, Seed + 2)), b = hash(float2(k, Seed + 9)), r = lerp(.022, .070, b * b);
        float2 at = float2((k - 1.5) * .40 + (a - .5) * .25, -.10 - .20 * a + .018 * sin(t * (.16 + .12 * b) + a * 9)), d = (p - at) / r;
        float l = length(d), on = smoothstep(1 + .0025 / r, 1 - .0025 / r, l), shade = saturate(dot(float3(d, sqrt(saturate(1 - l * l))), normalize(float3(sign(arch - at.x) * .5, .25, .65))));
        c = lerp(c, lerp(LightA * .40 + Base * .3, lerp(LightB, Tint, .5), shade) + .10 * pow(shade, 12), on); live *= 1 - on;
        float2 cast = float2(p.x - at.x, (deep - .10 - b * .16) * 3.4);
        c *= deep > 0 ? 1 - .38 * exp(-dot(cast, cast) / (r * r * 1.6)) : 1;
    }
    return float4(c, live);
}

float4 LandPS(Full i) : SV_Target
{
    float2 p = ((i.uv - .5) * float2(Size.x / Size.y, 1)) / BackScale + Camera * .4;
    float t = BackTime;
    float4 c;
    [branch] switch ((int)Backdrop)
    {
        case 10: c = sea(p, t); break;
        case 11: if (Urban.x <= 0) c = city(p, t); else { c = metro(p, t); if (Urban.x < .06) c = lerp(city(p, t), c, Urban.x / .06); } break;
        case 14: c = sunset(p, t); break;
        case 15: c = night(p, t); break;
        case 16: c = borealis(p, t); break;
        case 17: c = space(p, t); break;
        case 18: c = forest(p, t); break;
        case 19: c = mountains(p, t); break;
        default: c = dream(p, t); break;
    }
    if (Paper > 0) return float4(lerp(saturate(c.rgb), Base, .72), 0);
    return float4(max(c.rgb, 0) * BackLight * (Urban.x > 0 ? 1 : 1 + Audio.x * .15), saturate(c.a));
}

// ---------------------------------------------------------------- livelli morbidi, davanti allo sfondo

// Finestra bagnata. Ogni goccia che scivola ha un orario: a che ora passa da ogni altezza si calcola, non si ricorda. Così dopo di lei il vetro è pulito e poi
// si riempie di nuovo di goccioline, e tornando indietro nel brano si ritrova la stessa finestra. z: vetro senza condensa, w: quanto copre una goccia.
static const float Covers = .004;
float4 windowpane(float2 p)
{
    float amount = LayerB.w, t = LayerB.x + 400, slant = tan(clamp(LayerB.y, -1.1, 1.1)), clean = 0, body = 0, fresh = 1;
    float2 bend = 0, w = float2(p.x + p.y * slant, p.y + .62);
    for (int j = 0; j < 3; j++)
    {
        float columns = 3.6 + j * 3.3, x = w.x * columns + j * .37 + 40, id = floor(x), h = hash(float2(id, j * 31 + 3)), fall = lerp(.045, .13, h * h) * (1 + .25 * j), period = lerp(17, 43, hash(float2(id + 7, j)));
        // Dove il rumore cresce in fretta la goccia indugia, dove si ferma corre: scende a scatti, come fanno davvero.
        float2 pause = noiseSlope(float2(w.y * 6.5 + id * 3.1, id * 1.7 + j)), more = noiseSlope(float2(w.y * 17 + id * 5.3, id + 9 + j));
        float when = (w.y + pause.x * .068 + more.x * .013) / fall, slope = max(1 + pause.y * 6.5 * .068 + more.y * 17 * .013, .16) / fall;
        float at = (t + h * 97 - when) / period, n = floor(at), age = (at - n) * period;
        // Appena sotto la testa si vede la goccia che sta arrivando, che è quella del giro dopo.
        if (period - age < 1.2) { n += 1; age -= period; }
        float e = hash(float2(id * 3.3 + n * 13.7, j + 5)), v = hash(float2(id + n * 7.9, j + 77));
        [branch] if (e < amount * lerp(.95, .60, j * .5))
        {
            float path = .5 + (v - .5) * .46 + .13 * (noise(float2(w.y * 5 + v * 90, id)) - .5) + .07 * (noise(float2(w.y * 21 + v * 50, id + 4)) - .5);
            float2 d = float2((x - id - path) / columns, -age / slope);
            float r = lerp(.0062, .0135, v * v) * (1 - .18 * j) * (.72 + .30 * w.y), quick = saturate(.09 / (slope * fall) - .05);
            float l = length(float2(d.x * (1 + quick), d.y < 0 ? d.y * (.62 - .25 * quick) : d.y)) / r, inside = smoothstep(1, .85, l);
            float past = step(0, age), wide = r * (.80 - .42 * saturate(age * .22)) * (.62 + .75 * noise(float2(w.y * 75, id + v * 9)));
            float track = smoothstep(wide, wide * .55, abs(d.x)) * past * exp(-age * .30);
            bend += float2(-d.x / wide * .30, 0) * track * (1 - inside);
            clean = max(clean, max(track, smoothstep(r * 1.5, r * .8, abs(d.x)) * past * exp(-age * .11)));
            fresh *= 1 - smoothstep(r * 1.7, r * .95, abs(d.x)) * past * exp(-pow(age / (period * .42), 2));
            // Ciò che resta sulla scia: goccioline a distanze disuguali.
            float bead = p.y * 52 + v * 9, b = floor(bead), small = r * .46 * step(.52, hash(float2(b, id + n))) * hash(float2(b + 3, id)) * smoothstep(.15, .6, age) * smoothstep(9, 4, age);
            float2 z = float2(d.x + (hash(float2(b, id + 9)) - .5) * r * .5, (bead - b - .5) / 52);
            float m = length(z) / max(small, 1e-5), dot_ = smoothstep(1, .75, m) * step(1e-4, small);
            if (dot_ > body) { bend = -z / max(small, 1e-5); body = dot_; }
            if (inside > body) { bend = -d / r * float2(1, d.y < 0 ? .62 : 1); body = inside; }
        }
    }
    // Gocce ferme, di quattro misure: crescono piano, spariscono, e ogni volta rinascono altrove. Dove è appena passata una goccia grande non ce ne sono.
    for (int k = 0; k < 4; k++)
    {
        float scale = k == 0 ? 11 : k == 1 ? 25 : k == 2 ? 52 : 96, angle = k * .73 + .2;
        float2 g = rotate(p, angle) * scale + k * 7.7, id = floor(g), f = g - id - .5;
        float a = hash(id + k * 9.1), b = hash(id * 1.3 + 21 + k), at = t * (.010 + .022 * b) + a, n = floor(at), life = at - n;
        float u = hash(id + n * 5.1 + 57 + k), v = hash(id * 1.9 + n * 3.7 + k), on = step(hash(id * 2.1 + n * 9.7 + 80 + k), amount * (k == 0 ? .34 : k == 1 ? .52 : .74));
        [branch] if (on > 0)
        {
            float r = lerp(.10, .31, u * u) * smoothstep(0, .30, life) * smoothstep(1, .94, life) * fresh;
            float2 d = rotate(f - (float2(u, v) - .5) * .34, -angle);
            d.y *= .86 + .20 * v; d.x += d.y * (v - .5) * .3;
            float l = length(d) / max(r, 1e-4) * (k < 2 ? 1 + .22 * (noise(p * scale * 1.7 + k * 9) - .5) : 1), inside = smoothstep(1, k == 0 ? .88 : k == 1 ? .78 : .50, l) * smoothstep(.02, .06, r);
            if (inside > body) { bend = -d / max(r, 1e-4); body = inside; }
        }
    }
    // Dentro una goccia la deviazione è moltiplicata per quanto la goccia copre: chi legge tra un punto e l'altro ritrova così un orlo pulito.
    bend = clamp(bend, -1.1, 1.1);
    return float4(body > 0 ? bend * body : bend, max(clean, body), body);
}

// Gocce su un vetro. xy: quanto deviano la luce, z: vetro ripulito dall'appannamento, w: orlo illuminato.
float4 PanePS(Full i) : SV_Target
{
    float amount = LayerB.w, t = LayerB.x, slant = tan(clamp(LayerB.y, -1.1, 1.1));
    float2 p = (i.uv - .5) * float2(Size.x / Size.y, 1) / LayerB.z, bend = 0;
    [branch] if (LayerA.x > 0) return windowpane(p);
    float clean = 0, rim = 0;
    // Gocce ferme: nascono, restano un po', si asciugano.
    for (int k = 0; k < 2; k++)
    {
        float2 g = p * (k == 0 ? 15 : 34) + k * 7.7, id = floor(g), f = frac(g) - .5;
        float a = hash(id + k * 9.1), b = hash(id * 1.3 + 21 + k), c = hash(id + 57 + k), life = frac(t * (.03 + .05 * b) + a);
        float r = (.10 + .24 * c * c) * smoothstep(0, .05, life) * smoothstep(1, .75, life) * step(1 - amount * .75, hash(id * 2.1 + 80 + k));
        float2 d = f - (float2(a, b) - .5) * .5; d.y *= .88 + .2 * c;
        float l = length(d) / max(r, 1e-4), inside = smoothstep(1, .84, l);
        bend -= d / max(r, 1e-4) * inside * l; clean = max(clean, inside);
        rim += inside * smoothstep(.45, .95, l) * saturate(dot(d / max(l * r, 1e-4), float2(-.45, -.89)));
    }
    // Gocce che scivolano a scatti, ognuna nella sua colonna, e lasciano una scia pulita con goccioline. Il vento le inclina.
    p.x += p.y * slant;
    for (int j = 0; j < 2; j++)
    {
        float columns = 8 + j * 5, tall = .95 - j * .25, x = p.x * columns + j * .37, id = floor(x), side = hash(float2(id, j * 31 + 3));
        float y = p.y / tall - t * (.05 + .07 * side) - side * 9, row = floor(y), fy = y - row;
        float a = hash(float2(id, row + j * 19)), b = hash(float2(id + 40, row)), on = step(1 - amount * .8, hash(float2(id + 9, row * 1.7)));
        float phase = t * (.35 + .5 * a) + b * 6.28, head = .74 + .15 * sin(phase + .75 * sin(phase)), sway = .5 + (a - .5) * .5 + .05 * sin(p.y * 23 + a * 9) + .03 * sin(p.y * 51 + b * 7);
        float2 d = float2((frac(x) - sway) / columns, (fy - head) * tall);
        float r = (.011 + .011 * b) * on, l = length(float2(d.x, d.y * (d.y < 0 ? .62 : 1))) / max(r, 1e-5), inside = smoothstep(1, .84, l);
        float above = saturate((head - fy) / max(head, .01)), width = r * .62 * (1 - above * .8);
        float track = smoothstep(width, width * .55, abs(d.x)) * step(fy, head) * (1 - above) * on;
        bend -= d / max(r, 1e-5) * inside * l + float2(d.x / max(width, 1e-5), 0) * track * .35;
        clean = max(clean, max(inside, track));
        rim += inside * smoothstep(.45, .95, l) * saturate(dot(d / max(l * r, 1e-5), float2(-.45, -.89)));
        float2 bead = float2(d.x + (hash(float2(floor(p.y * 44), id)) - .5) * r * .5, (frac(p.y * 44) - .5) / 44);
        float small = r * .34 * step(.45, hash(float2(floor(p.y * 44), id + 3))) * (1 - above) * step(fy, head - .04), m = length(bead) / max(small, 1e-5), dot_ = smoothstep(1, .7, m) * step(1e-5, small);
        bend -= bead / max(small, 1e-5) * dot_ * m; clean = max(clean, dot_);
    }
    return float4(clamp(bend, -1, 1), clean, rim);
}

float4 mist(float2 p, float2 way, float t, float3 tone)
{
    float2 q = p / LayerB.z;
    float n = fbm(q * float2(1.3, 2.4) - way * t * .07 + fbm(q * 1.1 - float2(t * .045, 3)) * 1.3), near = fbm(q * float2(.55, 1.1) - way * t * .15 + 7);
    n = lerp(n, max(n, near), LayerA.w);
    float thick = saturate((n - lerp(.50, .12, LayerB.w)) * 2.7) * lerp(.25, 1, smoothstep(-.45, .45, p.y)) * LayerA.y;
    return float4(tone, 1) * min(thick * .85, .96);
}

float4 cover_(float2 p, float2 way, float t, float3 low, float3 high)
{
    float2 q = float2(p.x * 1.25, p.y * 2.1) / LayerB.z - way * t * .035;
    float bend = fbm(q * .8 + t * .010), n = fbm(q + bend * .9), toward = fbm(q + bend * .9 + float2(.10, -.20)), fine = fbm(q * 3.1 + bend * 1.6) - .5;
    float edge = lerp(.66, .26, LayerB.w), body = smoothstep(edge, edge + .24, n + fine * .22), light = saturate((n - toward) * 3.2 + .38 + fine * .8);
    return float4(lerp(low, high, light * light), 1) * body * min(LayerA.y, 1) * .92;
}

// Rete di luce sul fondo di una piscina: distanza dal confine tra celle che si muovono piano.
float web(float2 p, float t)
{
    p += float2(noise(p * .9 + t * .20), noise(p * .9 + 7 - t * .17)) * .8;
    float2 i = floor(p), f = p - i;
    float near = 9, next = 9;
    for (int k = 0; k < 9; k++)
    {
        float2 g = float2(k % 3 - 1, k / 3 - 1), d = g + .5 + .42 * sin(t * .8 + 6.2832 * float2(hash(i + g), hash(i + g + 53.7))) - f;
        float l = dot(d, d);
        if (l < near) { next = near; near = l; } else next = min(next, l);
    }
    return sqrt(next) - sqrt(near);
}

// Un livello per volta, in una superficie piccola che poi BackPS (o una copia, se sta davanti al testo) stende sull'immagine.
float4 SoftPS(Full i) : SV_Target
{
    float2 p = (i.uv - .5) * float2(Size.x / Size.y, 1) + Camera * (.35 + 3 * LayerA.w), way = float2(cos(LayerB.y), sin(LayerB.y));
    float t = LayerB.x, size = LayerB.z, some = LayerB.w, own = LayerC.w;
    float3 tone = LayerC.rgb;
    float4 o = 0;
    [branch] switch ((int)LayerA.x)
    {
        case 1: o = mist(p, way, t, Paper > 0 ? Base : own > 0 ? tone : LightA * .55 + LightB * .30 + Tint * .16); break;
        case 2: o = cover_(p, way, t, own > 0 ? tone * .30 : LightA * .30 + Base, own > 0 ? tone : lerp(LightB, Tint, .55) * .95); break;
        case 3:                                                 // raggi di luce
        {
            float2 from = rotate(p, -LayerB.y) - float2(-.75, -.95);
            float angle = atan2(from.x, from.y) / size, beams = noise(float2(angle * 9 + t * .10, Seed)) * .6 + noise(float2(angle * 23 - t * .16, Seed + 4)) * .4, dust = .75 + .25 * noise(p * 5 + float2(t * .2, -t * .1));
            float edge = lerp(.62, .24, some);
            o = float4((own > 0 ? tone : lerp(Tint, LightB, .30)) * smoothstep(edge, edge + .40, beams) * exp(-length(from) * .85) * dust * LayerA.y * 1.7, 0);
            break;
        }
        case 4:                                                 // temporale: nuvole basse e fulmini dentro le nuvole
        {
            float3 dark = own > 0 ? tone * .25 : Base * .7 + LightA * .10;
            o = cover_(p * float2(1, 1.15) + float2(0, .10), way, t * 1.6, dark, own > 0 ? tone * .7 : LightA * .42 + LightB * .20) * lerp(1, .35, smoothstep(-.10, .45, p.y));
            float id = floor(abs(Bolt)), e = frac(abs(Bolt)) * LayerA.y;
            float2 at = float2((hash(float2(id, 3)) - .5) * 1.3, -.34 + .16 * hash(float2(id, 8))), d = (p - at) * float2(1, 1.35);
            o.rgb += lerp(LightB, 1, .55) * e * exp(-dot(d, d) * 4.5) * (.25 + 1.1 * fbm(p * 3.2 / size + id));
            break;
        }
        case 5:                                                 // rifrazioni luminose, con i colori appena separati
        {
            float2 q = rotate(p, -LayerB.y) * 3.4 / size + float2(t * .10, 0);
            float3 split = lerp(8, float3(6.4, 8, 10.5), LayerA.w * 1.4), light = exp(-web(q, t) * split) * (.25 + 1.1 * exp(-web(q * 1.37 + 3, t * .8) * 4.5));
            o = float4((own > 0 ? tone : lerp(Tint, 1, .25)) * light * LayerA.y * lerp(.35, 1.1, some), 0);
            break;
        }
        case 6:                                                 // tubi al neon che attraversano lo schermo
        {
            for (int k = 0; k < 5; k++)
            {
                float here = saturate(some * 5 - k + .001), angle = LayerB.y + (hash(float2(k, Seed + 3)) - .5) * 2.2 + .10 * sin(t * .10 + k * 2);
                float2 q = rotate(p - float2((hash(float2(k, Seed + 5)) - .5) * 1.5, (hash(float2(k, Seed + 7)) - .5) * .8), -angle);
                float d = abs(q.y + .015 * sin(q.x * 4 + t * .4 + k)) / size, wave = .55 + .45 * sin(q.x * 2.2 - t * (.7 + .2 * k) + k * 1.9), hum = .88 + .12 * step(.12, hash(float2(floor(t * 9), k)));
                float3 gas = own > 0 ? tone : k % 3 == 0 ? Tint : k % 3 == 1 ? LightA * 1.5 : LightB * 1.5;
                o.rgb += (gas * (exp(-d * 9) * .30 + exp(-d * 34) * .55) + exp(-d * 260) * .55) * here * wave * hum * LayerA.y;
            }
            break;
        }
        case 7:                                                 // velo d'aurora
        {
            float2 light = curtains(rotate(p, -LayerB.y) / size + float2(0, .05), t) * lerp(.5, 1.5, some) * LayerA.y;
            o = float4(own > 0 ? tone * (light.x + light.y * .7) : lerp(LightA, Tint, .35) * light.x * 1.2 + LightB * light.y, 0);
            break;
        }
        case 8:                                                 // nastri di luce ondulati
        {
            float2 q = rotate(p, -LayerB.y);
            for (int k = 0; k < 8; k++)
            {
                float here = saturate(some * 8 - k + .001), y = (k - 3.5) * .035 + sin(q.x * (1.3 + .13 * k) + t * (.30 + .03 * k) + Seed + k * .4) * .17 * size + sin(q.x * 3.1 - t * .22 + k * .7) * .05 * size, d = abs(q.y - y);
                float3 ray = own > 0 ? tone : lerp(lerp(LightA, LightB, k / 7.0) * 1.4, Tint, .30);
                o.rgb += ray * (exp(-d * 120) * .55 + exp(-d * 17) * .13) * here * LayerA.y * (.6 + .4 * Audio.w);
            }
            break;
        }
        case 9:                                                 // luce che filtra dai bordi, come in una pellicola
        {
            float2 q = rotate(p, -LayerB.y);
            for (int k = 0; k < 3; k++)
            {
                float side = k == 1 ? -1 : 1, come = saturate(.55 + .55 * sin(t * (.13 + .05 * k) + k * 2.4 + Seed));
                float d = length((q - float2(side * (.95 - .10 * sin(t * .09 + k)), (k - 1) * .30 + .12 * sin(t * .11 + k * 3))) * float2(1, .55)) / size;
                o.rgb += (own > 0 ? tone : lerp(LightB, Tint, k * .4)) * exp(-d * lerp(4.6, 2.2, some)) * (.55 + .7 * noise(q * 2.1 + t * .08 + k * 5)) * come * LayerA.y * 1.35;
            }
            break;
        }
    }
    if (Paper > 0 && o.a <= 0) { float a = saturate(max(o.r, max(o.g, o.b)) * .6); o = float4((own > 0 ? tone : Tint) * a, a); }
    return o * LayerA.z;
}

// La saetta vera e propria: si disegna solo quando i lampi sono permessi.
float saetta(float2 p, float id)
{
    float x = (hash(float2(id, 3)) - .5) * 1.3, down = p.y + .40, long_ = .45 + .35 * hash(float2(id, 11));
    if (down < 0 || down > long_) return 0;
    float path = x + (noise(float2(down * 9, id)) - .5) * .20 + (noise(float2(down * 31, id + 5)) - .5) * .05, d = abs(p.x - path);
    float turn = .16 + .10 * hash(float2(id, 13)), arm = down - turn, other = arm > 0 && arm < .22 ? abs(p.x - path - arm * (hash(float2(id, 17)) < .5 ? .7 : -.7) - (noise(float2(down * 37, id + 9)) - .5) * .05) : 9;
    return (exp(-d * 420) + .30 * exp(-d * 60) + .6 * exp(-other * 620)) * saturate((long_ - down) * 9);
}

float4 BackPS(Full i) : SV_Target
{
    int kind = (int)Backdrop;
    float2 q = i.uv - .5, uv = i.uv, wide = float2(Size.x / Size.y, 1);
    float4 glass = float4(0, 0, 1, 0), ground;
    float2 lens = 0;
    float fog = 0, drop = 0;
    [branch] if (Air.x > 1)
    {
        // Finestra bagnata: dentro ogni goccia si vede la città capovolta, attorno il vetro è limpido al centro e appannato verso i margini.
        glass = Pane.SampleLevel(Linear, i.uv, 0);
        drop = glass.w * LayerA.z;
        bool wet = glass.w > Covers;
        lens = wet ? clamp(glass.xy / glass.w, -1.1, 1.1) : 0;
        float2 bends = float2(Size.y / Size.x, 1) * LayerA.z * lerp(.05, .30, LayerA.w), through = i.uv + lens * bends;
        uv += wet ? 0 : glass.xy * bends * .35;
        float margin = smoothstep(.34, 1.06, length(q * float2(1.75, 1.62) + float2(0, -.10))), breath = noise(q * wide * 3.1 + 5) * .5 + noise(q * wide * 8.3) * .25;
        fog = (1 - saturate(glass.z)) * LayerA.y * LayerA.z * saturate(.05 + margin * (.55 + breath));
        ground = soften(Field, uv, float4(Size.x / Size.y, 1, Air.w, 0), fog * 4.2);
        ground.a *= 1 - fog * .80;
        // Una goccia piccola contiene la stessa città di una grande: più è piccola, più la si legge rimpicciolita. All'orlo si mescola con ciò che ha attorno.
        float2 step_ = fwidth(through) * Size / Air.y;
        [branch] if (wet) ground = lerp(ground, soften(Field, through, float4(Size.x / Size.y, 1, Air.w, 0), clamp(log2(max(step_.x, step_.y)) + .9, 1.2, 6)), drop);
    }
    else if (Air.x > 0)
    {
        glass = Pane.SampleLevel(Linear, i.uv, 0) * float4(LayerA.zz, 1, LayerA.z);
        uv += glass.xy * float2(Size.y / Size.x, 1) * lerp(.05, .21, LayerA.w);
        fog = (1 - glass.z) * LayerA.y * LayerA.z;              // vetro appannato dove non è passata una goccia
        ground = soften(Field, uv, float4(Size.x / Size.y, 1, Air.w, 0), fog * 3.6);
        ground.a *= 1 - fog * .85;
    }
    else ground = Field.SampleLevel(Linear, uv, 0);
    float2 p = ((uv - .5) * wide + Camera * .35) / BackScale;
    float3 c = ground.rgb;
    [branch] if (kind == 4)
    {
        // Pavimento a griglia in prospettiva, con l'orizzonte appena sotto il centro.
        float floorY = p.y - .06, z = .16 / max(floorY, .001);
        float2 g = float2(p.x * z * 5, z * 5 + BackTime * .5), w = fwidth(g) * 1.2 + .015, on = 1 - smoothstep(0, w, abs(frac(g - .5) - .5));
        c += (LightA * .9 + Tint * .25) * max(on.x, on.y) * saturate(1.6 - z * .55) * .55 * BackLight * (1 + Audio.y * .8) * step(.001, floorY);
    }
    else if (kind == 6)
    {
        // Retino: punti che crescono dove la luce è più forte.
        float2 cell = p * 34; cell = float2(cell.x + cell.y, cell.y - cell.x) * .7071;
        float level = saturate(dot(abs(c - Base), 1.2) + .12 + .25 * Audio.x), r = length(frac(cell) - .5), w = fwidth(cell.x) * 1.2, dot_ = 1 - smoothstep(level * .62 - w, level * .62 + w, r);
        c = Paper > 0 ? lerp(c, LightA * .90, dot_ * .5) : c + (LightA + LightB) * .20 * dot_ * BackLight;
    }
    float4 veil = Veil.SampleLevel(Linear, uv, 0);
    c = c * (1 - veil.a) * (1 - LayerA.x) + veil.rgb * (Paper > 0 ? 1 : max(.7, BackLight));
    [branch] if (Urban.z > 0 && Paper <= 0)
    {
        // Nel vetro si riflette, appena, la copertina: come un'immagine alle spalle di chi guarda. Presta le sue forme, non i suoi colori.
        float2 at = float2(.5 - q.x * wide.x * .78 - .20, .5 + q.y * .78);
        float3 ghost = soften(Art, saturate(at), Picture, max(Picture.z - 4.6, 0)).rgb;
        float form = luma(ghost), here = smoothstep(.62, .15, abs(at.x - .5)) * smoothstep(.62, .2, abs(at.y - .5));
        c += (lerp(LightB, LightA, saturate(form * 1.2)) * form + ghost * .12) * Urban.z * here * .26 * (1 - drop) * step(.5, Picture.y);
    }
    if (Air.x > 1 && Paper <= 0)
    {
        float3 near = soften(Field, i.uv, float4(Size.x / Size.y, 1, Air.w, 0), Air.w - 3.4).rgb, breath = LayerC.w > 0 ? LayerC.rgb : LightA * .5 + LightB * .5;
        c = lerp(c, c * .80 + breath * .075 * BackLight, fog * .8);
        // L'orlo in basso raccoglie la luce, quello in alto resta scuro.
        c *= 1 - drop * .34 * smoothstep(.35, 1, length(lens));
        c += (near * 1.5 + breath * .22 * BackLight) * drop * smoothstep(.50, .98, length(lens)) * max(-lens.y, 0) * .85;
    }
    else if (Air.x > 0)
    {
        float3 breath = LayerC.w > 0 ? LayerC.rgb : LightA * .8 + LightB * .2;
        c = Paper > 0 ? c * (1 - .12 * glass.w) : lerp(c, c * .72 + breath * .10, fog * .75) + (Tint * .5 + .3) * glass.w * .16 * BackLight;
    }
    c = tame(c);
    if (Paper <= 0)
    {
        // Le luci vive superano il tetto del fondo. Nella città a strati ognuna ha il suo colore.
        float3 shine = Urban.x > 0 ? lerp(ground.rgb / max(max(ground.r, max(ground.g, ground.b)), .05), 1, .06) * .62 : lerp(Tint, 1, .35) * .44;
        // Più colorate, non più chiare: davanti al sole ci si deve poter leggere.
        [flatten] if (Urban.x < 0) { float3 rich = lerp(Tint, 1, .06); shine = rich * pow(luminance(shine) / max(luminance(rich), .01), 1 / 2.2); }
        c = lerp(c, max(c, shine * min(1, BackLight)), saturate(ground.a) * (1 - veil.a));
        [branch] if (Bolt < 0)                                  // negativo: i lampi sono permessi
        {
            float e = frac(-Bolt);
            c += (lerp(LightB, 1, .6) * .20 + saetta(q * wide, floor(-Bolt))) * e;
        }
    }
    c *= 1 - Vignette * smoothstep(.10, .62, dot(q, q) * 1.7) * (Paper > 0 ? .35 : 1);
    // Sui fondi chiari vale il limite opposto: mai così scuri da confondersi con il testo.
    if (Paper > 0) { float light = luminance(c); c = lerp(c, 1, saturate((.46 - light) / (1 - light))); }
    // La grana cambia 24 volte al secondo, come una pellicola. Ha granelli irregolari grandi quanto quelli di una stampa, a qualsiasi risoluzione:
    // un disturbo diverso in ogni punto, su uno schermo fitto, sembra invece un'immagine rovinata.
    [branch] if (Grain > 0) c += granular(i.pos.xy * min(1, 860 / Size.y)) * Grain * (.35 + .65 * sqrt(max(c.g, .02)));
    return float4(c + dither(i.pos.xy, 255), 1);
}

// ---------------------------------------------------------------- particelle

struct Mote { float4 pos : SV_Position; float2 p : TEXCOORD0; float4 color : TEXCOORD1; };

// La posizione dipende solo da numero e tempo: niente simulazione e niente stato.
Mote DustVS(uint v : SV_VertexID, uint id : SV_InstanceID)
{
    float own = Seed + LayerB.w * 13.7, a = hash(float2(id, own + 1)), b = hash(float2(id, own + 2.3)), c = hash(float2(id, own + 3.7)), d = hash(float2(id, own + 5.1));
    float t = LayerB.x, depth = pow(d, exp2(lerp(3, -1, LayerA.w)));                          // poche vicine, molte lontane
    int kind = (int)LayerA.x;
    bool bokeh = id % 19 == 7;
    float radius = 1, alpha = 1, stretch = 1, lean = 0, spin = 0;
    float3 color = LayerC.w > 0 ? LayerC.rgb : Dust, tone = color;
    float2 at;
    float twinkle = .55 + .45 * sin(t * (.7 + c * 1.6) + b * 50);
    if (kind == 2)                                              // stelle
    {
        radius = lerp(1.6, 7, pow(d, 6)); alpha = (.25 + .75 * c) * (.45 + .55 * sin(t * (.5 + c * 2) + a * 60));
        at = float2(frac(a + Camera.x * (.1 + depth * .5) + t * .0006), frac(b + Camera.y * (.1 + depth * .5)));
        radius *= d > .93 ? 2.4 : 1;
    }
    else if (kind == 3)                                         // pioggia
    {
        radius = lerp(.7, 1.5, depth); stretch = lerp(14, 34, depth); lean = -.10; alpha = .10 + .28 * depth;
        float y = frac(b + t * (.55 + .75 * depth));
        at = float2(frac(a + Camera.x * depth - y * .06), y * 1.3 - .15);
        tone = lerp(color, 1, .35);
    }
    else if (kind == 4)                                         // neve
    {
        radius = lerp(1.6, 8, depth); alpha = .35 + .4 * depth;
        at = float2(frac(a + Camera.x * (.2 + depth) + .03 * sin(t * (.3 + c * .5) + a * 30)), frac(b + t * (.018 + .05 * depth)) * 1.2 - .1);
        tone = lerp(color, 1, .5);
    }
    else if (kind == 5)                                         // bolle
    {
        radius = lerp(5, 34, depth); alpha = .30 + .35 * c;
        at = float2(frac(a + Camera.x * (.2 + depth) + .02 * sin(t * (.4 + c) + b * 40)), 1.12 - 1.24 * frac(b + t * (.016 + .03 * (1 - depth))));
    }
    else if (kind == 6)                                         // scintille
    {
        float life = frac(b + t * (.07 + .16 * c));
        radius = lerp(3.2, .8, life) * (.6 + d); alpha = (1 - life) * (1 - life) * (.6 + .4 * sin(t * 20 * c + a * 50)); stretch = 1.8; lean = .3 * sin(a * 20);
        at = float2(frac(a + .06 * sin(life * 7 + c * 20) * life + Camera.x * depth), 1.04 - life * (.5 + .7 * d));
        tone = lerp(LayerC.w > 0 ? color : Tint, 1, .25 * (1 - life));
    }
    else if (kind == 7)                                         // luci sospese
    {
        radius = lerp(28, 130, d); alpha = (.05 + .10 * c) * (.6 + .4 * sin(t * (.2 + c * .4) + a * 30));
        at = float2(frac(a + Camera.x * (.3 + d) + t * .003 * (c - .5)), frac(b + Camera.y * (.3 + d) + .02 * sin(t * .1 + a * 20)));
        tone = LayerC.w > 0 ? color : lerp(lerp(LightA, LightB, step(.5, c)), Dust, .45);
    }
    else if (kind == 8)                                         // petali: cadono, ondeggiano e girano su se stessi
    {
        radius = lerp(7, 24, depth); alpha = .55 + .35 * depth; stretch = .35 + .65 * abs(sin(t * (.5 + c) + a * 30)); spin = t * (.3 + .6 * c) * (a < .5 ? 1 : -1) + b * 20;
        at = float2(frac(a + Camera.x * (.2 + depth) + t * (.012 + .02 * depth) + .035 * sin(t * (.35 + c * .5) + b * 30)), frac(b + t * (.022 + .045 * depth)) * 1.2 - .1);
        tone = lerp(color, lerp(LayerC.w > 0 ? color : LightB, 1, .35), c * .7);
    }
    else if (kind == 9)                                         // lucciole: vagano e si accendono ognuna per conto suo
    {
        float pulse = saturate(sin(t * (.5 + c) + a * 60));
        radius = lerp(10, 26, d); alpha = .12 + .85 * pulse * pulse;
        at = float2(frac(a + Camera.x * (.3 + d) + .06 * sin(t * (.13 + .2 * c) + b * 40) + .02 * sin(t * .7 + a * 9)), .25 + .75 * b + .05 * sin(t * (.17 + .2 * d) + a * 50));
    }
    else if (kind == 10)                                        // vento: scie lunghe e qualche fogliolina trascinata
    {
        bool leaf = id % 6 == 1;
        float run = frac(a + t * (.10 + .22 * depth) * (leaf ? .8 : 1)), wave = .035 * sin(run * 9 + b * 30 + t * .4);
        radius = leaf ? lerp(2.5, 7, depth) : lerp(.6, 1.6, depth); stretch = leaf ? .45 + .5 * abs(sin(t * 2.1 + c * 30)) : lerp(70, 190, c); spin = Pi / 2 - .30 * cos(run * 9 + b * 30 + t * .4) + (leaf ? t * (1.5 + 2 * c) : 0);
        alpha = (leaf ? .55 : .05 + .15 * c * depth) * smoothstep(0, .15, run) * smoothstep(1, .85, run);
        at = float2(run * 1.3 - .15, b + wave);
        tone = lerp(color, 1, .3);
    }
    else if (kind == 11)                                        // stelle cadenti: ognuna ha il suo turno, poi il cielo torna fermo
    {
        float every = 5 + 11 * c, turn = t / every + a, n = floor(turn), life = frac(turn) * every / (.55 + .5 * d), e = hash(float2(id + 7, n)), f = hash(float2(id + 19, n)), angle = 1.05 + .35 * (e - .5);
        radius = lerp(1.6, 3.2, depth); stretch = lerp(60, 120, d); spin = -angle; alpha = step(life, 1) * sin(saturate(life) * Pi) * (.5 + .5 * depth);
        at = float2(lerp(-.05, .95, e), lerp(-.05, .42, f)) + float2(sin(angle) * Size.y / Size.x, cos(angle)) * saturate(life) * .42;
        tone = lerp(color, 1, .6);
    }
    else if (kind == 12)                                        // pioggia sottile, a folate: ogni goccia a ogni caduta è un'altra goccia
    {
        float run = b + t * (.62 + .85 * depth), n = floor(run), y = run - n, e = hash(float2(id + 3.1, n + own)), f = hash(float2(id + 11.7, n * 1.3 + own));
        float gust = noise(float2(e * 2.3 + t * .11, t * .19 + own)), slip = -.035 - .05 * noise(float2(t * .07, own));
        radius = lerp(.55, 1.25, depth) * (.75 + .5 * f); stretch = lerp(16, 46, depth) * (.6 + .8 * f); lean = slip * 1.3;
        at = float2(frac(e + Camera.x * depth - y * slip * -1 * Size.y / Size.x), y * 1.3 - .15);
        alpha = (.05 + .22 * depth * f) * smoothstep(.18, .62, gust) * lerp(.45, 1, smoothstep(.05, .55, at.y)) * smoothstep(1.02, .75, at.y);
        tone = lerp(lerp(LightB, LightA, smoothstep(.35, .65, noise(float2(e * 3.7, own)))) * .8 + color * .2, 1, .42);
    }
    else                                                        // polvere
    {
        radius = bokeh ? lerp(16, 58, d) : lerp(1.5, 5.2, depth); alpha = (bokeh ? .15 : .42 + .50 * depth) * twinkle;
        at.x = frac(a + Camera.x * (.2 + depth) + .012 * sin(t * (.25 + c * .4) + a * 40) + t * (.002 + .004 * c));
        at.y = 1.1 - 1.2 * frac(b + t * (.006 + .016 * depth) * (bokeh ? .6 : 1));
    }
    if (kind != 3 && kind != 6 && kind != 11 && kind != 12) alpha *= saturate(at.y * 7) * saturate((1 - at.y) * 7);
    radius *= DustScale * LayerB.z * (1 + Audio.z * .5);

    Mote o;
    o.p = float2(v & 1, v >> 1) * 2 - 1;
    float2 corner = o.p * radius * float2(1, stretch);
    corner.x += corner.y * lean;
    if (spin != 0) corner = rotate(corner, spin);
    float2 place = at * Size + corner;
    // Con una direzione scelta gira tutto il campo, allargato perché gli angoli dello schermo restino coperti.
    if (LayerB.y != 0) place = Size * .5 + rotate((at - .5) * length(Size) + corner, LayerB.y);
    o.pos = float4(place / Size * float2(2, -2) + float2(-1, 1), 0, 1);
    // Sopra l'intensità normale il colore va verso il bianco invece di saturarsi.
    o.color = float4(lerp(tone, 1, saturate(LayerA.y - 1) * .55), alpha * LayerA.y * LayerA.z);
    return o;
}

float4 DustPS(Mote i) : SV_Target
{
    float r = dot(i.p, i.p), shape = saturate(1 - r);
    int kind = (int)LayerA.x;
    if (kind == 5) { float l = sqrt(r); shape = smoothstep(.78, .92, l) * smoothstep(1, .95, l) + .10 * step(l, .95) + smoothstep(.22, 0, length(i.p - float2(-.38, -.42))) * .8; }
    else if (kind == 2) shape = shape * shape * shape + .5 * saturate(1 - abs(i.p.x) * 14) * saturate(1 - abs(i.p.y)) * shape + .5 * saturate(1 - abs(i.p.y) * 14) * saturate(1 - abs(i.p.x)) * shape;
    else if (kind == 7) shape = smoothstep(1, .82, sqrt(r)) * (.75 + .25 * r);
    else if (kind == 8) { float w = (1 - i.p.y * i.p.y) * (.55 + .30 * i.p.y); shape = smoothstep(w, w * .75, abs(i.p.x)) * step(abs(i.p.y), .98) * (.70 + .30 * smoothstep(0, .25, abs(i.p.x))); }
    else if (kind == 9) { float l = sqrt(r); shape = smoothstep(.17, .10, l) + .5 * pow(saturate(1 - l), 3); }
    else if (kind == 11) { float tail = saturate(i.p.y * -.5 + .5); shape = saturate(1 - abs(i.p.x) / max(.05, 1 - tail * .9)) * pow(1 - tail, 2.2) * saturate((1 - i.p.y) * 24); }
    else shape *= shape;
    float a = saturate(shape * i.color.a);
    return Paper > 0 ? float4(i.color.rgb * .8 * a * .7, a * .7) : float4(i.color.rgb * a, a * .4);
}

// ---------------------------------------------------------------- onde nelle parti senza voce

struct Swell { float4 pos : SV_Position; float2 p : TEXCOORD0; };

static const float Beyond = 1.16;

Swell WaveVS(uint v : SV_VertexID)
{
    Swell o;
    // Un po' più grande della figura: gli aloni finiscono qui fuori, e la cima più alta si vede intera. I paesaggi invece riempiono il loro riquadro.
    int kind = (int)WaveFx.x;
    o.p = (float2(v & 1, v >> 1) * 2 - 1) * (kind == 9 || kind == 10 || kind == 12 ? 1 : Beyond);
    o.pos = placed(float4((WaveBox.xy + o.p * WaveBox.zw) / Size * float2(2, -2) + float2(-1, 1), 0, 1));
    return o;
}

// Strada fatta da un'onda: 0 dove nasce, 1 al bordo.
float outward(float x) { float from = abs(WaveFx.z); return saturate((abs(x) - from) / (1 - from)); }

// Al centro c'è il suono di adesso, verso i lati quello di poco prima: ogni colpo nasce in mezzo e si allontana. Curva morbida tra i campioni.
float4 heard(float d)
{
    float at = saturate(d) * 94, k = floor(at), t = at - k, u = 1 - t;
    float4 w = float4(u * u * u, 3 * t * t * t - 6 * t * t + 4, 3 * u * u * u - 6 * u * u + 4, t * t * t) / 6;
    int i = (int)k;
    return Heard[max(i - 1, 0)] * w.x + Heard[i] * w.y + Heard[i + 1] * w.z + Heard[min(i + 2, 95)] * w.w;
}

// Lo stesso suono, ma con i passaggi arrotondati: le curve si gonfiano invece di spezzarsi. Oltre il centro continua specchiato.
float4 flowing(float d)
{
    float at = saturate(d) * 94, total = 0;
    float4 sum = 0;
    for (int k = -5; k <= 6; k++)
    {
        float place = floor(at) + k, w = exp(-(place - at) * (place - at) / 11);
        sum += Heard[min((int)abs(place), 95)] * w;
        total += w;
    }
    return min(sum / total * 1.3, 1);
}

// Reazione scelta dall'utente: a 0 la forma resta a mezza altezza, a 1 segue il suono, oltre allarga la differenza tra piano e forte senza saturare.
float4 react(float4 power)
{
    power = saturate(power);
    return WaveFx.w < 1 ? lerp(.3 * saturate(power * 20), power, WaveFx.w) : lerp(power, smoothstep(.06, .94, power) * 1.12, WaveFx.w - 1);
}

// Le luci dello sfondo sono scure per far leggere il testo: qui la stessa tinta serve accesa.
float3 vivid(float3 c) { return lerp(c / max(max(c.r, max(c.g, c.b)), .10), 1, .10); }

// Distanza in pixel da una curva, qualunque sia la sua pendenza.
float away(float v) { return abs(v) / max(length(float2(ddx(v), ddy(v))), 1e-5); }

// Quanto tempo fa è successo ciò che si vede in un punto, da 0 (adesso) a 1 (un secondo e mezzo): è questo che fa viaggiare il suono da una parte o dall'altra.
static const float Near = .25, Across = .5;
float travel(float x, float d) { int way = (int)WaveMore.x; return way == 1 ? (1 - x) * .5 * Across : way == 2 ? (1 + x) * .5 * Across : way == 3 ? 0 : d * Near; }

// A ogni colpo salta tutta la barra, nello stesso istante; ciò che viaggia è una scia sopra al salto. Se viaggiasse tutto, si vedrebbero insieme
// tre o quattro colpi vecchi e nel complesso la barra non si alzerebbe a nessuno.
// Con la protezione dai lampi (LayerA.x) la scia è più lieve: passando dopo il colpo, accenderebbe gli stessi punti una seconda volta.
float trail() { return lerp(.4, .15, LayerA.x); }
float4 beating(float ago) { return lerp(Heard[0], heard(ago), trail()); }
float4 swelling(float ago) { return lerp(Heard[0], flowing(ago), trail()); }

// La misura di una barra, da `least` a 1. Cambia soltanto quando arriva un colpo, quindi nessun movimento è inventato. ago: come in travel().
float own(float bar, float ago, float least)
{
    float age = ago * 1.5, n = LayerB.y, since = Hits[0][0];
    // Un colpo ogni nove centesimi al massimo: per il mezzo secondo che serve ne bastano sei.
    [branch] if (ago > 0) for (int k = 0; k < 6; k++) { float at = Hits[k / 4][k % 4]; if (at < age) n -= 1; else { since = at - age; break; } }
    return least + (1 - least) * lerp(hash(float2(bar, n - 1 + Seed)), hash(float2(bar, n + Seed)), smoothstep(0, .06, since));
}
// Verso in cui scorrono i disegni che si muovono da soli. Zero: restano dove sono.
float drift() { int way = (int)WaveMore.x; return way == 2 ? -1 : way == 3 ? 0 : 1; }
// Ai lati le onde si spengono. Se nascono dal centro calano per tutta la strada, altrimenti solo in fondo.
float fading(float x, float d) { float e = x * x; e *= e; return WaveMore.x < .5 ? 1 - d * d : 1 - e * e; }

// Più oscillazioni che si sommano possono superare il riquadro: oltre tre quarti dell'altezza rallentano, e la cima resta intera.
float held(float y) { float a = abs(y); return a < .75 ? y : sign(y) * (.75 + .25 * (1 - exp((.75 - a) / .25))); }

// Tre nastri che si torcono, uno per i bassi, uno per i medi, uno per gli alti.
float4 ribbons(float2 p, float d, float taper)
{
    float4 now = react(swelling(travel(p.x, d))), sum = 0;
    float t = LayerB.x, thin = clamp(WaveBox.w * .006, .7, 1.6);
    int way = (int)WaveMore.x;
    for (int k = 0; k < 3; k++)
    {
        float power = k == 0 ? now.x : k == 1 ? now.y : now.z, size = taper * (.08 + .90 * saturate(power)), f = 3.4 + k * 2.6, own = k * 2.1 + Seed;
        float go = t * (1.0 + .45 * k), back = t * (.7 + .3 * k), a, b;
        if (way == 0) { a = size * sin(p.x * f + go + own); b = -size * .72 * sin(p.x * f * .64 - back + own * 1.7 + .8); }
        else if (way == 3) { a = size * sin(p.x * f + own) * cos(go); b = -size * .72 * sin(p.x * f * .64 + own * 1.7 + .8) * cos(back + 1); }
        else { a = size * sin(p.x * f + go * 1.6 * drift() + own); b = -size * .72 * sin(p.x * f * .64 + back * 1.6 * drift() + own * 1.7 + .8); }
        float low = min(a, b), high = max(a, b), across = saturate((p.y - low) / max(high - low, 1e-3)) * 2 - 1;
        float soft = 1.5 / WaveBox.w, inside = smoothstep(low - soft, low + soft, p.y) * smoothstep(high + soft, high - soft, p.y);
        float first = away(p.y - a), second = away(p.y - b);
        float edge = saturate(thin + .5 - first) + .7 * saturate(thin + .5 - second), halo = exp(-first / (WaveBox.w * .05)) * .26 + exp(-second / (WaveBox.w * .05)) * .16;
        float3 tone = k == 0 ? vivid(LightA) : k == 1 ? vivid(Tint) : vivid(LightB);
        float body = inside * (.13 + .30 * across * across), light = (body + edge * .75 + halo) * (.45 + .55 * taper);
        sum += float4(tone * light + edge * .22 * taper, light);
    }
    return sum;
}

// Un fascio di fili che il suono apre e fa vibrare.
float4 threads(float2 p, float d, float taper)
{
    float4 now = react(swelling(travel(p.x, d))), sum = 0;
    float t = LayerB.x, thin = clamp(WaveBox.w * .005, .6, 1.4);
    int way = (int)WaveMore.x;
    float3 a = vivid(LightA), b = vivid(LightB), c = vivid(Tint);
    float wide = taper * (.07 + .66 * saturate(now.y)), deep = taper * .46 * saturate(now.x), fine_ = taper * .13 * saturate(now.z);
    for (int k = 0; k < 11; k++)
    {
        float s = k / 5.0 - 1, y;
        if (way == 0) y = wide * sin(p.x * 5.2 + t * 1.15 + s * 1.25 + Seed) + deep * sin(p.x * 9.5 - t * 1.6 + s * 2.1) + fine_ * sin(p.x * 21 + t * 4 + s * 2.6);
        else if (way == 3) y = wide * sin(p.x * 5.2 + s * 1.25 + Seed) * cos(t * 1.15 + s) + deep * sin(p.x * 9.5 + s * 2.1) * cos(t * 1.6) + fine_ * sin(p.x * 21 + s * 2.6) * cos(t * 4);
        else y = wide * sin(p.x * 5.2 + t * 2.0 * drift() + s * 1.25 + Seed) + deep * sin(p.x * 9.5 + t * 2.8 * drift() + s * 2.1) + fine_ * sin(p.x * 21 + t * 6 * drift() + s * 2.6);
        y = held(y);
        float far = away(p.y - y), line_ = saturate(thin + .5 - far) * (1 - .62 * abs(s)), halo = exp(-far / (WaveBox.w * .035)) * .085;
        float3 tone = s < 0 ? lerp(c, a, -s) : lerp(c, b, s);
        float light = (line_ + halo) * (.35 + .65 * taper);
        sum += float4(tone * light + line_ * .20 * taper, light);
    }
    return sum;
}

// Quanto è alta una colonna della fila, da 0 a 1. i: il suo numero, x: dove sta, da -1 a 1; ago: quanto indietro guardare, per sapere dov'era poco fa.
float column(float i, float x, float ago)
{
    int way = (int)WaveMore.x;
    float d = outward(x), bar = way == 0 ? abs(i + .5) : i + 200.5, power;
    float when = travel(x, d);
    float4 now = react(ago > 0 ? heard(ago) : beating(when));
    // Dal centro: in mezzo pesano i bassi, verso i lati gli alti. Sul posto: i bassi a sinistra, gli alti a destra. In viaggio ogni colonna ha la sua parte di ognuno.
    if (way == 0) power = lerp(lerp(now.x, now.y, saturate(d * 2.2)), lerp(now.y, now.z, .55), saturate(d * 2.2 - 1.1));
    else if (way == 3) power = lerp(lerp(now.x, now.y, saturate(x + 1)), now.z, saturate(x));
    else power = lerp(now.w, lerp(now.x, now.z, hash(float2(bar, Seed + 3))), .45);
    return fading(x, d) * own(bar, ago, .50) * saturate(power);
}

// I tre colori della scena, uno dopo l'altro.
static float Along = 0;                                         // da che parte della barra si è: -1 a sinistra, 1 a destra
float3 shade(float d)
{
    // Da un lato all'altro: fredda, bianca al centro, calda.
    if (Urban.x > 0) return lerp(lerp(vivid(LightB), vivid(LightA), smoothstep(-.75, .75, Along)), .93, .80 * exp(-Along * Along * 7));
    return lerp(lerp(vivid(Tint), vivid(LightA), smoothstep(0, .55, d)), vivid(LightB), smoothstep(.45, 1, d));
}

// Barre arrotondate, specchiate sopra e sotto.
float4 bars(float2 p)
{
    float pitch = max(WaveBox.w * .115, 6), x = p.x * WaveBox.z / pitch, i = floor(x), at = (i + .5) * pitch / WaveBox.z, d = outward(at), taper = fading(at, d);
    float r = pitch * .29, tall = max(WaveBox.w * .94 * column(i, at, 0), r);
    float2 q = float2((x - i - .5) * pitch, max(abs(p.y) * WaveBox.w - (tall - r), 0));
    float far = length(q) - r, shape = saturate(.5 - far), halo = exp(-max(far, 0) / (pitch * .8)) * .20;
    float tip = saturate(abs(p.y) * WaveBox.w / max(tall, 1)), light = (shape * (.62 + .38 * tip) + halo) * smoothstep(1, .82, d);
    return float4(shade(d) * light + shape * .16 * tip * taper, light);
}

// Un pannello di punti: quelli raggiunti dal suono si accendono, gli altri restano appena visibili.
float4 dots(float2 p)
{
    float pitch = max(WaveBox.w * .135, 7);
    float2 cell = p * WaveBox.zw / pitch, i = floor(cell), q = cell - i - .5;
    float at = (i.x + .5) * pitch / WaveBox.z, d = outward(at), high = abs(i.y + .5) * pitch / WaveBox.w, tall = column(i.x, at, 0) * .96;
    float on = smoothstep(-.10, .02, tall - high), far = (length(q) - .20 - .15 * on) * pitch, shape = saturate(.5 - far), halo = exp(-max(far, 0) / (pitch * .35)) * .22 * on;
    float light = (shape * lerp(.10 * smoothstep(1, .5, high), 1, on) + halo) * fading(at, d);
    return float4(shade(lerp(d, high, .5)) * light + shape * on * .14 * (1 - high), light);
}

// Tacche impilate dal basso, con un segno che resta in cima e scende piano.
float4 blocks(float2 p)
{
    float pitch = max(WaveBox.w * .20, 10), step_ = pitch * .46, x = p.x * WaveBox.z / pitch, i = floor(x), at = (i + .5) * pitch / WaveBox.z, d = outward(at);
    float up = (1 - p.y) * WaveBox.w, top = WaveBox.w * 1.84, tall = column(i, at, 0) * top, peak = tall;
    for (int k = 1; k < 8; k++) peak = max(peak, (column(i, at, k * .040) - k * k * .0125) * top);
    tall = lerp(tall, peak, LayerA.x);                  // con la protezione dai lampi il segno in cima non si stacca: sarebbe un secondo lampo a ogni colpo
    float n = floor(up / step_), side = abs(x - i - .5) * pitch - pitch * .38, level = abs(up - (n + .5) * step_) - step_ * .32;
    float shape = saturate(.5 - side) * saturate(.5 - level) * step(0, up), on = step((n + .5) * step_, max(tall, step_)), cap = n == floor(max(peak, step_) / step_) ? 1 : 0;
    float high = saturate(up / top), light = shape * max(on * (.55 + .45 * high), cap) * fading(at, d) + exp(-abs(up - tall) / (pitch * .9)) * .05 * saturate(.5 - side + 2) * on * step(0, up);
    return float4(shade(high) * light + shape * cap * .30, light);
}

// Il profilo del suono riempito di luce, con il suo riflesso sotto.
float4 relief(float2 p, float d)
{
    float s = travel(p.x, d), t = LayerB.x;
    float4 now = react(swelling(s));
    float fine_ = noise(float2(p.x * 7 + t * .9 * drift(), Seed)) * .6 + noise(float2(p.x * 19 + t * 1.7 * drift() + 40, Seed + 5)) * .4;
    if ((int)WaveMore.x == 3) fine_ = lerp(fine_, .5 + .5 * sin(t * 1.4 + p.x * 9), .35);
    float line_ = .28, tall = fading(p.x, d) * (.05 + (.55 * now.x + .35 * now.y + .35 * now.z * fine_) * (.45 + .75 * fine_)) * 1.05;
    tall = tall < .85 ? tall : .85 + .35 * (1 - exp((.85 - tall) / .35));
    bool below = p.y > line_;
    float y = below ? (p.y - line_) * 1.9 : line_ - p.y, crest = away(y - tall), thin = clamp(WaveBox.w * .007, .8, 1.8);
    float body = smoothstep(tall + 2 / WaveBox.w, tall - 2 / WaveBox.w, y) * (.12 + .42 * saturate(y / max(tall, .05))), edge = saturate(thin + .5 - crest), halo = exp(-crest / (WaveBox.w * .05)) * .22;
    float light = (body + edge * .85 + halo) * (below ? .34 * saturate(1 - (p.y - line_) * 1.6) : 1) * smoothstep(1, .9, abs(p.x));
    return float4(shade(saturate(d * .8 + .2 * y)) * light + edge * (below ? .05 : .22), light);
}

// Distanza dal centro e angolo, da 0 in alto a ±1 in basso. Attorno a una copertina quadrata il giro ne segue i lati.
float2 around(float2 p)
{
    float2 q = p * WaveBox.zw / WaveBox.w, e = abs(q);
    float n = lerp(2, 7, WaveMore.w), r = pow(pow(max(e.x, 1e-4), n) + pow(max(e.y, 1e-4), n), 1 / n);
    // In un arco il giro finisce sull'orizzontale: ±1 è lì, e quello che sta sotto non si disegna.
    return float2(r, atan2(q.x, -q.y) / 3.14159265 * (WaveFx.z < 0 ? 2 : 1));
}
float arched(float turn) { return WaveFx.z < 0 ? smoothstep(1.05, 1, abs(turn)) : 1; }

// Barre disposte a raggiera.
float4 wheel(float2 p)
{
    float Count = WaveFx.z < 0 ? 24 : 48;
    float2 polar = around(p);
    float inner = abs(WaveFx.z), x = polar.y * Count, i = clamp(floor(x), -Count, Count - 1), at = (i + .5) / Count, room = 1 - inner, turn = LayerB.x * .05 * (WaveMore.x > .5 ? drift() : 0);
    float d = abs(at), taper = 1, power;
    int way = (int)WaveMore.x;
    float when = way == 0 ? d * Near : way == 3 ? 0 : frac(at * .5 + (way == 1 ? .5 : -.5) + 1) * Across;
    float4 now = react(beating(when));
    float bar = way == 0 ? abs(i + .5) : i + 80.5;
    if (way == 0 || way == 3) power = lerp(lerp(now.x, now.y, saturate(d * 2.2)), lerp(now.y, now.z, .55), saturate(d * 2.2 - 1.1)); else power = lerp(now.w, lerp(now.x, now.z, hash(float2(bar, Seed))), .45);
    float pitch = polar.x * WaveBox.w * 3.14159265 / 48, r = min(pitch * .30, WaveBox.w * room * .12), tall = max(room * .90 * own(bar, 0, .50) * saturate(power) * WaveBox.w, r * 1.2);
    float along = (polar.x - inner) * WaveBox.w;
    float2 q = float2((x - i - .5) * pitch, along < r ? min(along - r, 0) : max(along - (tall - r), 0));
    float far = length(q) - r, shape = saturate(.5 - far), halo = exp(-max(far, 0) / (pitch * .6)) * .18 * smoothstep(inner - .06, inner, polar.x), tip = saturate(along / max(tall, 1));
    float seen = arched(polar.y), light = (shape * (.62 + .38 * tip) + halo) * seen;
    return float4(shade(d) * light + shape * .16 * tip * seen, light);
}

// Anelli di luce che il suono deforma.
float4 halo(float2 p)
{
    float2 polar = around(p);
    float inner = abs(WaveFx.z), room = 1 - inner, a = polar.y * 3.14159265, d = abs(polar.y), t = LayerB.x, thin = clamp(WaveBox.w * .006, .8, 1.8);
    int way = (int)WaveMore.x;
    float4 now = react(swelling(way == 0 ? d * Near : 0)), sum = 0;
    float ends = WaveFx.z < 0 ? smoothstep(1, .86, d) : 1;
    for (int k = 0; k < 3; k++)
    {
        float power = k == 0 ? now.x : k == 1 ? now.y : now.z, turn = t * (.5 + .22 * k) * (way == 2 ? -1 : way == 3 ? 0 : 1) + k * 2.1 + Seed;
        float bend = .5 + .5 * (way == 3 ? sin(a * (3 + k)) * cos(t * (1.2 + .3 * k)) : sin(a * (3 + k) + turn * (k == 1 ? -1 : 1)));
        float radius = inner + room * (.08 + .07 * k + .62 * saturate(power) * bend), far = away(polar.x - radius);
        float edge = saturate(thin + .5 - far), glow = exp(-far / (WaveBox.w * .035)) * .30, body = polar.x < radius ? smoothstep(inner - .05, radius, polar.x) * .16 : 0;
        float3 tone = k == 0 ? vivid(LightA) : k == 1 ? vivid(Tint) : vivid(LightB);
        float light = (edge * .85 + glow + body) * smoothstep(1.08, .98, polar.x) * ends;
        sum += float4(tone * light + edge * .20 * ends, light);
    }
    return sum;
}

// Colline una davanti all'altra: quelle lontane seguono i bassi, quelle vicine gli alti.
float4 hills(float2 p, float d)
{
    float u = (1 - p.y) * .5, t = LayerB.x, s = travel(p.x, d);
    float4 now = react(swelling(s)), sum = 0;
    for (int k = 0; k < 4; k++)
    {
        float power = k == 0 ? now.x : k == 1 ? lerp(now.x, now.y, .7) : k == 2 ? now.y : now.z, f = 1.6 + k * 1.1, go = t * (.05 + .06 * k) * drift();
        // Sopra la cima più alta che questa fila può avere resta solo aria.
        [branch] if (u > (.52 - .11 * k) * .9 + (.40 - .04 * k) * saturate(power) * 1.1 + .08) continue;
        float land = noise(float2(p.x * f + go + k * 13, Seed + k)) * .65 + noise(float2(p.x * f * 2.7 + go * 1.8 + k * 31, Seed + k + 9)) * .35;
        if ((int)WaveMore.x == 3) land = lerp(land, .5 + .5 * sin(p.x * f * 2 + k * 2 + Seed), .4) ;
        float crest = (.52 - .11 * k) * (.35 + .55 * land) + (.40 - .04 * k) * saturate(power) * (.25 + .85 * land), far = away(u - crest);
        float inside = smoothstep(crest + .004, crest - .004, u), deep = saturate((crest - u) / .42), edge = saturate(1.6 - far), glow = exp(-far / (WaveBox.w * .03)) * .22 * (1 - inside);
        float3 tone = shade(1 - k / 3.0);
        float4 layer = float4(tone * (.40 * (1 - deep) * (1 - deep) + .05) + edge * (tone * .55 + .10), .62 + .30 * edge) * inside;
        sum = layer + sum * (1 - layer.a * .75) + float4(tone, 1) * glow;
    }
    return sum;
}

// Fasci di luce che salgono dal basso, ognuno con la sua parte di suono.
float4 beams(float2 p)
{
    float u = (1 - p.y) * .5, t = LayerB.x;
    float4 sum = 0;
    for (int k = 0; k < 10; k++)
    {
        float part = hash(float2(k, Seed)), place = frac((k + .5) / 10 + t * .018 * drift() + part * .04), at = place * 2 - 1, d = abs(at);
        // Un fascio non arriva più lontano di così: gli altri qui non si vedono.
        [branch] if (abs(p.x - at) > .10 + .66 * u) continue;
        float4 now = react(beating(travel(at, d)));
        float power = saturate(part < .4 ? now.x : part < .72 ? now.y : now.z), lean = (.10 + .22 * hash(float2(k, Seed + 4))) * sin(t * (.25 + .3 * part) + k * 2.4) * (.4 + power);
        float across = abs(p.x - at - lean * u) / (.022 + .085 * u + .02 * power), body = exp(-across * across), core = exp(-across * across * 9), high = .45 + .95 * power;
        float light = (body * .62 + core * .38) * smoothstep(min(high, 1), min(high, 1) * .12, u) * (.22 + .95 * power) * smoothstep(0, .08, place) * smoothstep(1, .92, place);
        sum += float4(shade(k % 3 * .5) * light + core * light * .22, light);
    }
    return sum;
}

// Cerchi che si allargano come in uno stagno: ogni colpo di adesso è un cerchio che tra poco sarà lontano.
float4 ripples(float2 p)
{
    float2 q = p * WaveBox.zw / WaveBox.w;
    int way = (int)WaveMore.x;
    float r = length(q);
    if (way == 1 || way == 2) { q.x += drift() * r * .42; r = length(q); }
    float inner = abs(WaveFx.z), s = saturate((r - inner) / (1 - inner)), t = LayerB.x;
    float4 now = react(beating(way == 3 ? 0 : s * .6)), calm = react(flowing(way == 3 ? 0 : s * .6));
    float hit = saturate((now.w - calm.w * .70) * 2.6), wave = way == 3 ? cos(s * 40) * cos(t * 3) : cos(s * 40 - t * 5), crest = saturate(.5 + .5 * wave), line_ = pow(crest, 5);
    float ends = WaveFx.z < 0 ? smoothstep(0, .22, -q.y / max(r, 1e-3)) : 1;
    float light = (line_ * (.14 + .86 * now.w) + crest * hit * .55) * pow(1 - s, 1.25) * smoothstep(inner - .01, inner + .04, r) * ends;
    return float4(shade(s) * light + line_ * (.08 + .22 * hit) * (1 - s) * ends, light);
}

// Le onde passate, una riga dietro l'altra fino all'orizzonte.
// Il profilo di una riga dell'orizzonte, da 0 a 1, e la sua pendenza.
float2 row(float x, float id, float slide) { return noiseSlope(float2(x * 7 + id * 3.7 + slide, id + Seed)) * float2(.6, 4.2) + noiseSlope(float2(x * 21 + id * 9.1, id + Seed + 7)) * float2(.4, 8.4); }

float4 horizon(float2 p, float d)
{
    const int Rows = 14;
    float t = LayerB.x, go = drift(), step_ = go == 0 ? .7 : frac(t * .9), open_ = 1, thin = clamp(WaveBox.w * .005, .9, 2), slide = go * (WaveMore.x > .5 ? t * .8 : 0);
    float2 pixel = 1 / WaveBox.zw;
    float4 sum = 0, even = react(min(float4(LayerA.yzw, 0) * 2, 1));
    [loop] for (int k = 0; k < Rows && open_ > .004; k++)
    {
        // k = 0 è la riga più vicina: quelle dietro si vedono solo dove lei non le copre.
        float depth = saturate((k + step_) / Rows), near = 1 - depth, base = -.62 + 1.55 * near * near, wide = .30 + .70 * near, x = p.x / wide, id = k - floor(t * .9) * (go == 0 ? 0 : 1);
        // Le righe lontane sono suono passato, ma il colpo di adesso le solleva e le accende tutte.
        // Con la protezione dai lampi l'altezza segue piano il suono, e il colpo si vede nella luce: se le righe saltassero, ognuna passerebbe più volte sugli stessi punti.
        int i = (int)(depth * 60);
        float4 past = Heard[i], now = react(lerp(Heard[0], past, .5));
        float4 lift = even;
        if (LayerA.x == 0) lift = react(lerp(past, Heard[0], .5));
        float bell = exp(-x * x * 5.0), high = (.06 + 1.45 * (lift.x * .5 + lift.y * .35 + lift.z * .35)) * bell * (.40 + .60 * near);
        // Sopra la cima più alta che questa riga può avere non c'è niente da disegnare.
        [branch] if (p.y > base - high - .085)
        {
            float2 land = row(x, id, slide);
            float crest = base - high * land.x, steep = high * (land.y - 10 * x * land.x) * pixel.x / wide, v = p.y - crest, far = abs(v) / max(length(float2(steep, pixel.y)), 1e-5);
            // La riga davanti a tutte compare e se ne va piano: finché è trasparente non nasconde quelle dietro.
            float here = saturate((k + step_) * 1.5);
            float edge = saturate(thin * (.5 + near) + .5 - far), glow = exp(-far / (WaveBox.w * .025)) * .30, fade = saturate(near * 1.6) * here * smoothstep(1, .75, abs(x)) * lerp(.45 + .75 * now.y, .45 + .85 * now.y, LayerA.x);
            float light = (edge + glow) * open_ * fade;
            sum += float4(shade(depth) * light + edge * open_ * fade * .25 * bell, light);
            open_ *= lerp(1, smoothstep(crest + .004, crest - .004, p.y), here);
        }
    }
    return sum;
}

// Dietro alle parole la barra copre il fondo invece di sommarsi, e non supera un limite di luce: il testo si deve leggere. Sui fondi chiari il limite è verso lo scuro.
float3 under(float3 c, float limit)
{
    if (Paper <= 0) return c * pow(min(1, limit / max(luminance(c), 1e-3)), 1 / 2.2);
    c *= .75;
    float light = pow(luminance(c), 1 / 2.2);
    return lerp(c, 1, saturate((pow(limit, 1 / 2.2) - light) / (1.001 - light)));
}

float4 WavePS(Swell i) : SV_Target
{
    int kind = (int)WaveFx.x;
    Along = i.p.x;
    float d = outward(i.p.x), taper = WaveMore.x < .5 ? (1 - d * d) * (1 - d * d) : fading(i.p.x, d);
    if (WaveFx.z < 0) taper *= smoothstep(0, .34, d);         // accanto al titolo i fili si aprono da un punto, non da un taglio
    float4 c;
    [branch] if (kind == 3) c = bars(i.p);
    else if (kind == 2) c = threads(i.p, d, taper);
    else if (kind == 4) c = dots(i.p);
    else if (kind == 5) c = blocks(i.p);
    else if (kind == 6) c = relief(i.p, d);
    else if (kind == 7) c = wheel(i.p);
    else if (kind == 8) c = halo(i.p);
    else if (kind == 9) c = hills(i.p, d);
    else if (kind == 10) c = beams(i.p);
    else if (kind == 11) c = ripples(i.p);
    else if (kind == 12) c = horizon(i.p, d);
    else c = ribbons(i.p, d, taper);
    // Gli aloni si spengono prima del bordo del riquadro.
    if (WaveFx.z < 0 && kind < 7) c *= smoothstep(0, .06, abs(i.p.x) + WaveFx.z);
    if (kind < 7) c *= smoothstep(Beyond, 1.04, abs(i.p.y)) * smoothstep(1, .97, abs(i.p.x));
    else if (kind == 7 || kind == 8) c *= smoothstep(Beyond, 1.04, max(abs(i.p.x), abs(i.p.y)));
    else if (kind == 9 || kind == 10 || kind == 12)
    {
        // Queste figure arrivano ai bordi dello schermo. Se il riquadro finisce prima, sfumano invece di essere tagliate.
        float2 low = WaveBox.xy - WaveBox.zw, high = WaveBox.xy + WaveBox.zw;
        if (low.x > 1) c *= smoothstep(-1, -.72, i.p.x);
        if (high.x < Size.x - 1) c *= smoothstep(1, .72, i.p.x);
        if (high.y < Size.y - 1) c *= smoothstep(1, .55, i.p.y);
        if (low.y > 1) c *= smoothstep(-1, -.7, i.p.y);
    }
    if (WaveHole.z > 0)
    {
        // Attorno a titolo e artista le onde si aprono, da qualunque parte arrivino.
        // Una figura grande e luminosa ha bisogno di una radura larga: un rettangolo netto si vedrebbe più del titolo.
        float2 far = max(abs(i.p - WaveHole.xy) - WaveHole.zw, 0) * WaveBox.zw / (Size.y * (kind >= 9 && kind != 11 ? .16 : .045));
        c *= smoothstep(0, 1, length(far));
    }
    c *= WaveFx.y * WaveMore.y;
    float a = saturate(c.a);
    float3 pure = saturate(c.rgb / max(c.a, 1e-4));
    float4 result = Paper > 0 ? float4(pure * .62 * a, a) * .85 : float4(saturate(c.rgb), a * .55);
    if (WaveMore.z > 0) result = float4(under(pure, WaveMore.z) * a, a);
    if (LayerB.w > 0)
    {
        // Insieme al testo: solo nella zona delle parole vale il loro limite. Nell'overlay non si sa che cosa c'è sotto, quindi lì si fa trasparente.
        float2 far = ((LayerC.zw - abs(i.p - LayerC.xy)) * WaveBox.zw / Size.y + .02) / .075;
        result = lerp(result, LayerB.z < 0 ? result * .3 : float4(under(pure, LayerB.z) * a, a), smoothstep(0, 1, min(far.x, far.y)) * LayerB.w);
    }
    return LinearAlpha > 0 ? encode(result) : result;
}

// ---------------------------------------------------------------- prospettiva comune

// Ruota il piano della composizione attorno al centro dello schermo e lo proietta.
float4 project(float2 q, float2 tilt)
{
    float2 p = (q - Size * .5) / Size.y;
    float3 r = float3(p, 0);
    r = float3(r.x * cos(tilt.y), r.y, -r.x * sin(tilt.y));
    r = float3(r.x, r.y * cos(tilt.x) - r.z * sin(tilt.x), r.y * sin(tilt.x) + r.z * cos(tilt.x));
    float w = 1 + r.z / 1.6;
    float2 s = r.xy * float2(Size.y / Size.x, 1) * 2;
    return float4(s.x, -s.y, 0, w);
}

// ---------------------------------------------------------------- oggetti

struct Thing { float4 pos : SV_Position; float2 p : TEXCOORD0; };

Thing PropVS(uint v : SV_VertexID)
{
    Thing o;
    float2 corner = float2(v & 1, v >> 1) * 2 - 1;
    // Un po' di spazio in più per ombra, bagliore e barra di avanzamento.
    o.p = corner * (PropLight.y > 0 || PropLook.w > 0 ? 2.1 : 1.35);
    // L'oggetto ruota attorno al proprio asse verticale: più vicino da un lato, più lontano dall'altro. La custodia 3D si gira da sé.
    float sway = (int)PropFx.x == 8 || PropFx.y == 0 ? 0 : PropFx.y + .05 * sin(Time * .35 + Seed);
    float2 local = rotate(o.p, PropLook.x) * PropBox.z;
    float depth = 1 + local.x * sin(sway) / Size.y / 1.4;
    if (PropLight.w > 0) local.y = 2 * (PropSize.y + .015) * PropBox.z - local.y;
    float2 at = PropBox.xy + float2(local.x * cos(sway), local.y);
    float4 clip = float4(at / Size * float2(2, -2) + float2(-1, 1), 0, 1);
    float2 middle = PropBox.xy / Size * float2(2, -2) + float2(-1, 1);
    clip.xy = middle + (clip.xy - middle) / depth;
    o.pos = placed(float4(clip.xy * depth, 0, depth));
    return o;
}

float square(float2 p, float2 half_, float r) { float2 d = abs(p) - half_ + r; return length(max(d, 0)) + min(max(d.x, d.y), 0) - r; }
float cover(float d) { return saturate(.5 - d / max(fwidth(d), 1e-5)); }
float3 hue(float h) { return saturate(abs(frac(h + float3(0, .667, .333)) * 6 - 3) - 1); }
// Iridescenza. In un brano che segue la copertina gira tra le sue tinte: un arcobaleno su un'immagine in bianco e nero sarebbe un colore estraneo.
float3 sheen(float h)
{
    if (PropSize.z * Picture.y <= 0) return hue(h);
    float3 a = LightA / max(.08, max(LightA.r, max(LightA.g, LightA.b))), b = LightB / max(.08, max(LightB.r, max(LightB.g, LightB.b)));
    float at = frac(h) * 3, part = smoothstep(0, 1, frac(at));
    return .7 * (at < 1 ? lerp(a, Tint, part) : at < 2 ? lerp(Tint, b, part) : lerp(b, a, part));
}
float4 over(float4 top, float4 under) { return top + under * (1 - top.a); }
float4 ink(float3 c, float a) { return float4(c * a, a); }

// Riflesso a ventaglio tipico delle superfici incise a cerchi concentrici.
float fan(float2 p, float angle, float sharp) { float2 n = normalize(p + 1e-5); return pow(abs(dot(n, float2(cos(angle), sin(angle)))), sharp); }

float4 disc(float2 p, float shine)
{
    float r = length(p);
    float body = cover(r - 1) * cover(.115 - r);
    float2 label = rotate(p, -PropBox.w) * .5 + .5;
    float3 c = artwork(label, 0) * .82;
    float bare = max(smoothstep(.235, .225, r), smoothstep(.955, .965, r));
    float3 metal = .55 + .2 * noise(float2(r * 60, 0));
    float2 n = p / max(r, 1e-4);
    float a = atan2(n.y, n.x);
    float3 rainbow = sheen(a * .64 + r * 1.3 + .08 * PropBox.w);
    float glint = fan(p, .9, 14) + fan(p, 2.3, 26) * .7;
    c = lerp(c, metal, bare) + rainbow * glint * .55 * shine + glint * .18 * shine;
    c *= .92 + .08 * sin(r * 260);
    float alpha = body * lerp(1, .55, smoothstep(.205, .195, r));
    float rim = smoothstep(.985, .995, r) * .35 + smoothstep(.010, 0, abs(r - .22)) * .25;
    return ink(c + rim, alpha);
}

float4 record_(float2 p, float shine)
{
    float r = length(p), body = cover(r - 1) * cover(.018 - r);
    float groove = noise(float2(r * 210, 1)) * .5 + .5 * noise(float2(r * 70, 7)), gap = smoothstep(.006, .002, abs(frac(r * 5.2) - .5) / 5.2);
    float3 c = .018 + .022 * groove;
    float glint = fan(p, .75 + .015 * sin(PropBox.w), 20) + fan(p, 2.45, 40) * .5;
    c += (LightA * .35 + Tint * .5 + .18) * glint * (.35 + .65 * groove) * .6 * shine * (1 - gap * .6);
    c += smoothstep(.97, .99, r) * .05;
    float2 label = rotate(p, -PropBox.w);
    float3 art = artwork(label / .36 * .5 + .5, 0) * .9;
    c = lerp(c, art, cover(r - .355));
    c += smoothstep(.008, 0, abs(r - .355)) * .1;
    return ink(c, body);
}

float4 sleeve(float2 p, float shine)
{
    float d = square(p, .9, .9 * PropLook.z);
    float3 c = artwork(p / .9 * .5 + .5, 0);
    float sweep = frac(Time * .045 + Seed) * 5 - 2.5, band = exp(-pow((p.x + p.y * .45 - sweep) * 3.2, 2));
    c += band * .20 * shine + smoothstep(.012, 0, abs(d + .008)) * .18 * min(shine, 1);
    return ink(c, cover(d));
}

float4 jewel(float2 p, float shine)
{
    // Il disco esce a destra da una custodia trasparente con la copertina.
    float4 disk = disc((p - float2(.42, 0)) / .70, shine);
    float2 q = p + float2(.33, 0);
    float d = square(q, float2(.84, .78), .025);
    float3 art = artwork((q - float2(.05, 0)) / float2(1.48, 1.48) + .5, 0) * .92;
    float page = cover(square(q - float2(.05, 0), float2(.74, .74), .008));
    float hinge = cover(square(q + float2(.765, 0), float2(.05, .76), .005));
    float4 box = ink(lerp(LightA * .15 + .06, art, page), max(page, .42));
    box = lerp(box, ink(float3(.05, .05, .06) + .05 * step(.5, frac(q.y * 14)), .9), hinge);
    float sweep = frac(Time * .04 + Seed) * 5 - 2.5;
    float glass = exp(-pow((q.x - q.y * .5 - sweep) * 4, 2)) * .22 + exp(-pow((q.x - q.y * .5 - sweep - .35) * 9, 2)) * .14;
    box.rgb += (glass * shine + smoothstep(.014, 0, abs(d + .010)) * .32 + smoothstep(.2, 0, abs(q.y + .77) + .15) * .1) * max(box.a, .5);
    return over(box * cover(d), disk);
}

float4 cassette(float2 p, float shine)
{
    float d = square(p, float2(1.02, .65), .06);
    float3 shell = lerp(LightA, LightB, saturate(p.x * .5 + .5)) * .55 + .07;
    shell += smoothstep(.02, 0, abs(d + .012)) * .16;
    float4 c = ink(shell, cover(d));
    float label = cover(square(p - float2(0, -.10), float2(.88, .42), .03));
    float3 paper = lerp(float3(.93, .91, .86), artwork(float2(p.x / 1.76 + .5, (p.y + .10) / .84 * .48 + .5), 0), step(.12, p.y));
    paper = lerp(paper, Tint * .8, step(abs(p.y + .36), .035));
    c = over(ink(paper, label), c);
    float window_ = cover(square(p - float2(0, -.06), float2(.52, .17), .08));
    float4 w = ink(float3(.035, .03, .035), 1);
    for (int s = -1; s <= 1; s += 2)
    {
        float2 q = p - float2(.34 * s, -.06);
        float wound = lerp(.30, .17, s < 0 ? PropFx.w : 1 - PropFx.w), r = length(q);
        w = over(ink(float3(.12, .07, .05) + .03 * sin(r * 300), cover(r - wound)), w);
        float a = atan2(q.y, q.x) - PropBox.w * s * .5;
        float teeth = step(.55, abs(frac(a / Pi * 3) - .5) * 2);
        w = over(ink(float3(.88, .87, .84), cover(r - .105) * (1 - cover(r - lerp(.075, .05, teeth)))), w);
    }
    w.rgb += exp(-pow((p.x - p.y * .7 - (frac(Time * .05) * 4 - 2)) * 4, 2)) * .10 * shine;
    c = over(w * window_, c);
    float trap = cover(max(abs(p.x) - .56 - (p.y - .45) * .3, abs(p.y - .57) - .08));
    c = over(ink(shell * .75, trap), c);
    for (int k = -1; k <= 1; k += 2)
    {
        c = over(ink(.02, cover(length(p - float2(.40 * k, .575)) - .028)), c);
        for (int j = -1; j <= 1; j += 2) c = over(ink(shell * .45, cover(length(p - float2(.93 * k, .57 * j)) - .025)), c);
    }
    return c * cover(d);
}

float4 crystal(float2 p, float shine)
{
    // Solido convesso definito da piani: l'intersezione è esatta e non richiede passi.
    float3 from = float3(p * 1.05, -3), to = float3(0, 0, 1);
    float yaw = PropBox.w * .55, pitch = .45 + .25 * sin(Time * .23);
    float near = -99, far = 99; float3 normal = 0, back = 0;
    for (int k = 0; k < 14; k++)
    {
        float3 n;
        if (k < 12) { float a = (k % 6) * Pi / 3 + (k / 6) * Pi / 6; n = normalize(float3(cos(a), k < 6 ? .62 : -.62, sin(a))); }
        else n = float3(0, k == 12 ? 1 : -1, 0);
        n.xz = rotate(n.xz, yaw); n.yz = rotate(n.yz, pitch);
        float away = dot(n, to), at = ((k < 12 ? .82 : .98) - dot(n, from)) / (abs(away) < 1e-4 ? 1e-4 : away);
        if (away < 0) { if (at > near) { near = at; normal = n; } } else if (at < far) { far = at; back = n; }
    }
    float inside = far - near, a = saturate(inside * 24);
    if (a <= 0) return 0;
    float facing = -normal.z, rim = pow(1 - saturate(facing), 2.4);
    float3 bounce = reflect(to, normal), bent = refract(to, normal, .72);
    float3 c = lerp(LightA, LightB, saturate(bent.x * 1.4 + .5)) * (.35 + .5 * saturate(bent.y + .5)) + Tint * pow(saturate(dot(back, normalize(float3(.4, .7, .5)))), 6) * .8;
    c += sheen(dot(back, float3(.5, .3, .2)) * 2) * .12 * shine;
    c += pow(saturate(dot(bounce, normalize(float3(-.5, -.7, -.5)))), 18) * 1.1 * shine + rim * (.35 + .5 * Tint);
    c += smoothstep(.09, 0, inside) * .4 * Tint;
    // Vetro scuro con spigoli luminosi: davanti può passare il testo.
    c = lerp(c * .30, c, saturate(rim * .8 + smoothstep(.10, .02, inside)));
    return ink(c * (1 + Audio.x * .4), a * .86);
}

float4 rings(float2 p, float shine)
{
    float4 sum = 0;
    for (int k = 0; k < 7; k++)
    {
        float size = .22 + k * .13 + Audio.y * .03 * (k % 3), lean = .35 + .6 * abs(sin(Time * .11 + k * .7 + Seed));
        float2 q = rotate(p, PropBox.w * .12 * (k % 2 == 0 ? 1 : -1) + k * .55);
        q.y /= max(lean, .12);
        float r = length(q), d = abs(r - size) * lean, a = atan2(q.y, q.x);
        float arc = smoothstep(.15, .45, frac(a / (2 * Pi) + k * .21)), wide = fwidth(d);
        float line_ = smoothstep(.0075 + wide, .0075 - wide * .5, d) * arc, soft = exp(-d * 34) * .20 * arc * shine;
        float3 tone = lerp(lerp(LightA, LightB, k / 6.0) * 1.4, Tint, .35 + .3 * (k % 2));
        sum += float4(tone * (line_ + soft), line_ * .8 + soft * .3) * (.55 + .45 * Audio.w);
    }
    return saturate(sum);
}

// Un raggio contro la custodia 3D: copertina davanti, dorso a sinistra, plastica trasparente sui bordi.
float4 caseRay(float2 p, float yaw, float shine, float lod)
{
    const float Far = 4.2, W = .86, H = .84, D = .085;
    float3 from = float3(0, 0, -Far), to = float3(p, Far);
    from.xz = rotate(from.xz, yaw); to.xz = rotate(to.xz, yaw);
    float3 half_ = float3(W, H, D), inverse = 1 / (abs(to) < 1e-5 ? 1e-5 : to), a = (-half_ - from) * inverse, b = (half_ - from) * inverse, low = min(a, b), high = max(a, b);
    float near = max(low.x, max(low.y, low.z)), far = min(high.x, min(high.y, high.z));
    if (near > far) return 0;
    float3 at = from + to * near;
    float light = .80 + .20 * cos(yaw - .5);
    if (near == low.z)
    {
        bool front = to.z > 0;
        float2 uv = float2(front ? at.x + W : W - at.x, at.y + H) / (2 * float2(W, H));
        float spine = .115, edge = min(min(at.x + W, W - at.x), min(at.y + H, H - at.y));
        float2 page = float2((uv.x - spine) / (1 - spine), uv.y);
        float2 fit = Picture.x > 1 ? float2(1 / Picture.x, 1) : float2(1, Picture.x);
        float3 c = Picture.y > .5 ? Art.SampleLevel(Linear, (page - .5) * fit + .5, front ? lod : max(lod, 3.5)).rgb : generated(page);
        if (!front) c = c * .35 + .03;
        // Cerniera di plastica scura con le sue righe.
        if (uv.x < spine) c = .045 + .05 * step(.5, frac(uv.y * 26)) * step(.35, uv.x / spine) + .06 * smoothstep(.02, 0, abs(uv.x - spine));
        float sweep = frac(Time * .04 + Seed) * 4 - 2 + yaw * 2.2, gloss = exp(-pow((at.x + at.y * .5 - sweep) * 3.4, 2)) * .24 + exp(-pow((at.x + at.y * .5 - sweep - .34) * 9, 2)) * .13;
        c = c * light + gloss * shine + smoothstep(.022, .004, edge) * .24;
        return float4(c, 1);
    }
    float3 body = Picture.y > .5 ? Art.SampleLevel(Linear, float2(.04, .5), max(Picture.z - 3, 0)).rgb : LightA;
    float bands = near == low.x ? smoothstep(.72, .80, abs(at.z) / D) : 1;                                    // sul dorso la carta colorata sta tra due bordi di plastica
    float stripe = near == low.x ? step(abs(at.y), .55) * step(abs(at.z), D * .22) * .55 : 0;                 // il titolo, a quella distanza, è una riga chiara
    return float4(lerp(body * .75 + stripe, .10 + body * .25, bands) * (near == low.y ? .55 : .70 + .3 * light) + .05 * shine, 1);
}

float4 case3d(float2 p, float shine)
{
    float yaw = PropFx.y + .62 * sin(PropBox.w * .5);
    float2 dx = ddx(p) * .25, dy = ddy(p) * .25;
    // Quattro raggi per pixel: bordi puliti da qualsiasi angolo.
    return (caseRay(p + dx * .5 + dy * 1.5, yaw, shine, Fine) + caseRay(p - dx * .5 - dy * 1.5, yaw, shine, Fine) + caseRay(p + dx * 1.5 - dy * .5, yaw, shine, Fine) + caseRay(p - dx * 1.5 + dy * .5, yaw, shine, Fine)) / 4;
}

float4 PropPS(Thing i) : SV_Target
{
    int kind = (int)PropFx.x;
    float shine = PropFx.z;
    float2 p = i.p;
    Fine = max(0, log2(max(fwidth(p.x), 1e-6) * .5 * exp2(Picture.z)));
    float4 c;
    [branch] switch (kind)
    {
        case 1: c = disc(p, shine); break;
        case 2: c = record_(p, shine); break;
        case 3: c = jewel(p, shine); break;
        case 4: c = cassette(p, shine); break;
        case 5: c = sleeve(p, shine); break;
        case 6: c = crystal(p, shine); break;
        case 7: c = rings(p, shine); break;
        case 9: c = 0; break;                                   // la sola barra di avanzamento
        default: c = case3d(p, shine); break;
    }
    if (Urban.w > 0 && (kind < 6 || kind == 8) && Paper <= 0)
    {
        // La copertina sta nella stanza: prende la luce che entra dalla finestra, fredda da un lato e calda dall'altro. Una copertina chiara
        // non deve accendersi da sola: le sue luci si abbassano più delle sue ombre. Dalla parte della casa arriva un poco della finestra accesa.
        float grey = luma(c.rgb), side = saturate(p.x * .5 + .5);
        float3 night = (grey * grey * .42 + grey * .20) * lerp(pure(LightB), pure(LightA), saturate(p.x * .5 + p.y * .25 + .5)) * lerp(.95, .60, saturate(p.y * .5 + .5));
        c.rgb = lerp(c.rgb, night + c.rgb * .16, Urban.w) * lerp(1, .28, Urban.w) + float3(1, .62, .26) * grey * side * side * side * Urban.y * Urban.w * .12;
    }
    // Ombra morbida sotto l'oggetto: lo stacca dal fondo. La stessa sagoma, più larga, dà il bagliore.
    float2 s = p - rotate(float2(.05, .09), -PropLook.x);
    float2 squeeze = kind == 8 ? float2(max(.35, abs(cos(PropFx.y + .62 * sin(PropBox.w * .5)))), 1) : 1;
    #define SHAPE(at) (kind <= 2 || kind >= 6 && kind < 8 ? length(at) - 1 : kind == 3 ? min(square(at + float2(.33, 0), float2(.84, .78), .03), length(at - float2(.42, 0)) - .70) : kind == 4 ? square(at, float2(1.02, .65), .06) : kind == 8 ? square(at, float2(.88, .86) * squeeze, .04) : square(at, .9, max(.02, .9 * PropLook.z)))
    if (kind < 6 || kind == 8) c = over(c, float4(0, 0, 0, saturate(.55 * PropLight.x) * smoothstep(.22, -.12, SHAPE(s)) * (Paper > 0 ? .5 : 1)));
    if (PropLight.y > 0 && kind < 9)
    {
        float d = max(SHAPE(p), 0), glow = (exp(-d * 4.2) * .55 + exp(-d * 15) * .35) * PropLight.y * (1 + Audio.y * .5) * saturate((2.05 - max(abs(p.x), abs(p.y))) * 4);
        float3 tone = lerp(max(LightA, LightB), Tint, .45);
        c = Paper > 0 ? over(c, ink(tone, saturate(glow * .6))) : c + float4(tone * glow, glow * .25) * (1 - c.a);
    }
    if (PropLook.w > 0)
    {
        // Barra di avanzamento sotto titolo e artista, che sono testo vero.
        float2 q = p - float2(0, PropLook.w);
        float bar = cover(square(q, float2(PropSize.x, .013), .013)), done = PropSize.x * (2 * PropFx.w - 1);
        float3 tone = Paper > 0 ? Tint : lerp(Tint, 1, .55);
        c = over(ink(tone, bar * lerp(.24, .95, cover(q.x - done))), c);
        c = over(ink(tone, cover(length(q - float2(done, 0)) - .028)), c);
    }
    if (PropLight.w > 0) c *= PropLight.z * .5 * saturate(1 - (PropSize.y - p.y) / (PropSize.y * 1.1)) ;
    return c * PropLook.y;
}

// ---------------------------------------------------------------- testo

struct Glyph { float4 pos : SV_Position; float2 uv : TEXCOORD0; float3 at : TEXCOORD1; nointerpolation uint id : TEXCOORD2; float height : TEXCOORD3; };

Glyph TextVS(uint v : SV_VertexID, uint id : SV_InstanceID)
{
    Item it = Items[id];
    float2 corner = float2(v & 1, v >> 1);
    // La scia sporge da entrambi i lati. Due lettere vicine si sormontano di un soffio: per un arrotondamento potrebbe restare tra loro una fessura larga un pixel.
    // Di quanto: poco più dell'errore di calcolo, che cresce con la misura dell'immagine. Se si sormontassero di più, ogni tanto quella riga di pixel si accenderebbe due volte.
    // Un segno sporge di un pixel, quanto basta al suo bordo irregolare per sfumare: senza, comparirebbe e sparirebbe a scatti.
    float2 p = (corner * 2 - 1) * (it.box.zw + abs(it.more.xy) * .5 + (it.more.w > 0 ? 1 : Size.x * 4e-7));
    float2 q = it.box.xy + float2(dot(p, it.turn.xy), dot(p, it.turn.zw));
    corner = p / it.box.zw * .5 + .5;
    Glyph o;
    o.uv = lerp(it.uv.xy, it.uv.zw, corner);
    o.at = float3(lerp(it.clip.z, it.clip.w, corner.x), q.y, corner.y);
    if (Mirror > 0) q.y = 2 * Mirror - q.y;
    o.height = q.y;
    o.pos = placed(any(Tilt != 0) ? project(q, Tilt) : float4(q / Size * float2(2, -2) + float2(-1, 1), 0, 1));
    o.id = id;
    return o;
}

float4 TextPS(Glyph i) : SV_Target
{
    Item it = Items[i.id];
    float inside = saturate(i.at.y - it.clip.x) * saturate(it.clip.y - i.at.y);
    float sharp, soft;
    [branch] if (it.more.w > 0)
    {
        // Un segno tracciato a mano: il bordo superiore e quello inferiore non sono perfettamente dritti.
        float2 whole = it.box.zw * 2, at = i.uv * whole, edge = min(at, whole - at);
        edge.y -= (noise(float2(at.x * .013, it.box.z + i.uv.y * 2)) - .3) * min(1.5, whole.y * .04);
        sharp = saturate(min(edge.x, edge.y) + .5); soft = 0;
    }
    else [branch] if (any(it.more.xy != 0))
    {
        // Scia del movimento: la media di dove la parola è passata. Fuori dal suo posto nella tavola ci sono le altre parole, che non contano.
        const int Steps = 20;
        float2 along = it.more.xy / (it.box.zw * 2) * (it.uv.zw - it.uv.xy) / Steps, at = i.uv - along * (Steps * .5 - frac(52.9829189 * frac(dot(i.pos.xy, float2(.06711056, .00583715)))));
        sharp = soft = 0;
        for (int k = 0; k < Steps; k++, at += along)
        {
            float here = all(at > it.uv.xy) && all(at < it.uv.zw) ? 1.0 / Steps : 0;
            sharp += here * Sheet.SampleLevel(Linear, at, 0).a; soft += here * Halo.SampleLevel(Linear, at, 0).r;
        }
    }
    else { sharp = Sheet.SampleLevel(Linear, i.uv, 0).a; soft = Halo.SampleLevel(Linear, i.uv, 0).r; }

    // Il fuori fuoco passa alla versione sfocata già pronta, senza calcolare sfocature a ogni fotogramma.
    float shape = lerp(sharp, soft, it.more.w > 0 ? 0 : smoothstep(0, 1, it.fx.z)) * inside;
    float edge = abs(it.fx.y), on = 1 - smoothstep(it.fx.x - edge, it.fx.x + edge, i.at.x);
    float4 color = lerp(it.unlit, it.lit, on);
    [branch] if (it.more.z > 0 && on < 1)
    {
        // Il contorno sta dentro alla lettera: non la ingrossa, e quando si riempie non cambia forma.
        float2 texel = (it.uv.zw - it.uv.xy) / (it.box.zw * 2) * it.more.z;
        float inner = 1;
        for (int k = 0; k < 12; k++) { float2 turn; sincos(k * .5236, turn.y, turn.x); inner = min(inner, Sheet.SampleLevel(Linear, i.uv + turn * texel, 0).a); }
        shape = lerp(saturate(sharp - inner) * inside, shape, on);
    }
    color.rgb = lerp(color.rgb, Paper > 0 ? LightA : LightA * 1.25 + .12, Gradient * smoothstep(.30, .85, i.at.z));      // qui LightA è il colore scelto per la sfumatura del testo

    float fill = shape * color.a;
    float glow = soft * max(0, it.fx.w) * on * it.lit.a * inside;
    // Ombra e alone si spengono insieme mentre una lettera è tagliata, altrimenti se ne vedrebbe il bordo.
    float seen = saturate(1.6 * max(it.unlit.a * (1 - on), it.lit.a * on)) * saturate(abs(it.fx.w) * 10) * inside, cast = saturate(soft * 1.7), ring = 0;
    [branch] if (any(Edge.xyz != 0) && it.more.w <= 0)
    {
        // L'ombra spostata viene dalla sfocatura già pronta: due letture in più, nessun passaggio in più.
        float2 texel = (it.uv.zw - it.uv.xy) / (it.box.zw * 2) * it.box.w, at = clamp(i.uv - texel * Edge.y * float2(.75, 1), it.uv.xy, it.uv.zw);
        cast = lerp(saturate(Halo.SampleLevel(Linear, at, 0).r * 1.7), Sheet.SampleLevel(Linear, at, 0).a, Edge.z);
        [branch] if (Edge.x > 0)
        {
            // Lo stesso spessore da ogni parte: la lettera più vicina, cercata tutt'intorno a due distanze.
            for (int k = 0; k < 16; k++)
            {
                float2 turn; sincos(k * .3927, turn.y, turn.x);
                ring = max(ring, max(Sheet.SampleLevel(Linear, clamp(i.uv + turn * texel * Edge.x, it.uv.xy, it.uv.zw), 0).a, Sheet.SampleLevel(Linear, clamp(i.uv + turn.yx * texel * Edge.x * .55, it.uv.xy, it.uv.zw), 0).a));
            }
            // Con le parole fuori fuoco o in corsa il contorno resterebbe indietro.
            ring *= (1 - smoothstep(0, .6, it.fx.z)) * saturate(1 - length(it.more.xy) * .15) * seen;
        }
    }
    float shade = cast * Shadow * seen;

    // Dal basso verso l'alto: ombra, alone (quasi solo luce), carattere.
    // Una parola con un colore suo (segnata da un bordo negativo) fa luce di quel colore, le altre di quello dell'accento.
    float4 under = float4(lerp(it.lit.rgb, it.fx.y < 0 ? it.lit.rgb : Tint, .75) * glow + Edge.w * shade, saturate(shade + glow * (Paper > 0 ? 1 : .30)));
    under = lerp(under, float4(Edge.www, 1), ring);
    float4 result = float4(color.rgb * fill + under.rgb * (1 - fill), fill + under.a * (1 - fill));
    if (Mirror > 0) result *= MirrorAlpha * saturate(1 - (i.height - Mirror) / (Size.y * .26)) * saturate((Size.y * .99 - i.height) / (Size.y * .08));
    return LinearAlpha > 0 ? encode(result) : result;
}

// ---------------------------------------------------------------- aloni, calcolati una volta per frase

// Ogni parola ha la sua sfocatura, proporzionata al corpo: fx.x contiene il raggio in pixel della tavola degli aloni.
float Blur(Glyph i, float2 direction, uniform bool fromSheet)
{
    float sigma = Items[i.id].fx.x, spacing = max(1, sigma * 3 / 16), sum = 0, total = 0;
    float4 cell = Items[i.id].uv;
    for (int k = -16; k <= 16; k++)
    {
        float x = k * spacing, weight = exp(-x * x / (2 * sigma * sigma));
        float2 uv = clamp(i.uv + direction / Size * x, cell.xy, cell.zw);
        sum += weight * (fromSheet ? Sheet.SampleLevel(Linear, uv, 0).a : Halo.SampleLevel(Linear, uv, 0).r);
        total += weight;
    }
    return sum / total;
}

float4 BlurHPS(Glyph i) : SV_Target { return Blur(i, float2(1, 0), true); }
float4 BlurVPS(Glyph i) : SV_Target { return Blur(i, float2(0, 1), false); }

// ---------------------------------------------------------------- effetti sull'intera immagine

float4 take(float2 uv) { return Scene.SampleLevel(Linear, uv, 0); }

/// Bagliore (colore) e orlo caldo della pellicola (alfa). Leggono zone larghe molti punti: a un quarto della misura il risultato è lo stesso, con un sedicesimo del lavoro.
float4 HaloPS(Full i) : SV_Target
{
    float4 map = float4(Size.x / Size.y, 1, floor(log2(max(Size.x, Size.y))), 0), light = 0;
    if (Bloom > 0)
    {
        float3 halo = soften(Scene, i.uv, map, 3).rgb * .30 + soften(Scene, i.uv, map, 4.5).rgb * .38 + soften(Scene, i.uv, map, 6).rgb * .32;
        // Solo ciò che è davvero luminoso si allarga: il fondo scuro resta scuro e il testo leggibile.
        light.rgb = halo * smoothstep(.05, .42, max(halo.r, max(halo.g, halo.b)));
    }
    if (Printed.z > 0)
    {
        // La luce forte attraversa l'emulsione, rimbalza sul dorso della pellicola e torna su rossa: un orlo caldo e stretto attorno alle sole alte luci.
        float near = dot(soften(Scene, i.uv, map, 2.5).rgb, float3(.3, .59, .11)), far = dot(soften(Scene, i.uv, map, 4).rgb, float3(.3, .59, .11));
        light.a = smoothstep(.30, .85, near) * .55 + smoothstep(.22, .75, far) * .45;
    }
    return light;
}

float4 PostPS(Full i) : SV_Target
{
    float2 uv = i.uv, view = float2(Size.x / Size.y, 1), q = uv - .5;
    float aberration = FxA.x, tape = FxA.y, glitch = FxA.z, liquid = FxA.w;

    if (liquid > 0)
    {
        float2 p = q * view * 3;
        uv += (float2(noise(p + Time * .35), noise(p.yx + 7 - Time * .3)) - .5) * .045 * liquid + sin(p.yx * 4 + Time * float2(1.1, .9)) * .0035 * liquid;
    }
    float split = aberration * (.0025 + .010 * dot(q, q) * 2) * (1 + Audio.x * .8);
    if (glitch > 0)
    {
        // Strisce spostate per pochi istanti; tra un disturbo e l'altro l'immagine è pulita.
        float beat = floor(Time * 9), burst = step(1 - glitch * .38, hash(float2(beat, Seed)));
        float band = floor(uv.y * lerp(6, 26, hash(float2(beat, 3)))), move = hash(float2(band, beat)) - .5;
        uv.x += burst * move * step(.55, hash(float2(band, beat + 9))) * .09 * glitch;
        split += burst * .006 * glitch;
    }
    if (tape > 0)
    {
        float row = floor(uv.y * Size.y / 3);
        uv.x += (hash(float2(row, floor(Time * 24))) - .5) * .0016 * tape + sin(uv.y * 9 + Time * 1.7) * .0011 * tape;
        float roll = frac(uv.y - Time * .07), tear = exp(-pow((roll - .5) * 34, 2));
        uv.x += tear * (hash(float2(row, floor(Time * 30))) - .3) * .03 * tape;
        split += .0014 * tape;
    }

    float4 c;
    float blur = FxB.x * smoothstep(.16, .62, length(q * float2(1, 1.15))) * .014;
    if (blur > .0003)
    {
        c = 0;
        for (int k = 0; k < 16; k++)
        {
            float a = k * 2.39996, r = sqrt((k + .5) / 16);
            float2 at = uv + float2(cos(a), sin(a)) * r * blur / view;
            float4 s = take(at);
            if (split > 0) { s.r = take(at + q * split * 2).r; s.b = take(at - q * split * 2).b; }
            c += s / 16;
        }
    }
    else
    {
        c = take(uv);
        if (split > 0)
        {
            float2 o = q * split * 2 + float2(split * .35, 0);
            float4 red = take(uv + o), blue = take(uv - o);
            c.r = red.r; c.b = blue.b; c.a = max(c.a, max(red.a, blue.a));
        }
    }
    if (tape > 0)
    {
        float lines_ = .5 + .5 * cos(i.pos.y * Pi * 2 / max(3, Size.y / 360)), grey = dot(c.rgb, float3(.3, .59, .11));
        c.rgb = lerp(c.rgb, grey * float3(1.04, 1, .94), .22 * tape) * (1 - .24 * tape * lines_);
        c.rgb += (hash(i.pos.xy + floor(Time * 24) * 31) - .5) * .07 * tape * c.a;
    }
    if (FxB.z > 0 && FxB.w > 0)
    {
        // Riflesso anamorfico: una striscia orizzontale e pochi aloni sulla diagonale.
        float2 lamp = float2(.72 + .12 * sin(Time * .13 + Seed), .24 + .05 * cos(Time * .17)) - .5, d = (q - lamp) * view;
        float power = FxB.z * (.45 + .55 * Audio.x + .2 * sin(Time * .7));
        float3 light = Tint * exp(-abs(d.y) * 130) * exp(-abs(d.x) * 2.2) * .55 + lerp(Tint, 1, .5) * exp(-dot(d, d) * 260) * .7;
        for (int k = 1; k < 5; k++)
        {
            float2 g = (q + lamp * (.35 * k - .2)) * view;
            light += lerp(LightA, LightB, k / 4.0) * smoothstep(.05 * k * .5 + .02, .05 * k * .5, length(g)) * .10;
        }
        c.rgb += light * power * (Paper > 0 ? .3 : 1);
    }
    if (Bloom > 0 || Printed.z > 0)
    {
        float4 light = Glow.SampleLevel(Linear, uv, 0);
        c.rgb += light.rgb * Bloom * .55 * (1 - c.rgb) * (Paper > 0 ? .2 : 1);
        c.rgb += light.a * float3(.95, .26, .07) * Printed.z * .60 * (1 - c.rgb) * (Paper > 0 ? .15 : 1);
    }
    c.rgb += FxB.y * (Paper > 0 ? -.2 : 1) * lerp(Tint, 1, .4) * c.a;
    if (FxB.w > 0) c.rgb += dither(i.pos.xy, 255);
    c = saturate(c);
    return LinearAlpha > 0 ? encode(c) : c;
}

float4 CopyPS(Full i) : SV_Target { return Scene.SampleLevel(Linear, i.uv, 0); }
// Una vista che svanisce: Bloom è quanto ne resta.
float4 FadePS(Full i) : SV_Target { return Scene.SampleLevel(Linear, i.uv, 0) * Bloom; }

// ---------------------------------------------------------------- dietro al testo dell'overlay

float4 PlatePS(Full i) : SV_Target
{
    float2 p = i.pos.xy - Plate.xy, half_ = Plate.zw;
    int kind = (int)PlateFx.x;
    float radius = min(PlateFx.z, min(half_.x, half_.y)), a, line_ = 0;
    float2 q = abs(p) - half_ + radius;
    float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - radius;
    if (kind == 1)
    {
        // Il velo è pieno dietro alle parole e si perde prima del bordo della finestra: non deve sembrare un riquadro.
        a = 1 - smoothstep(-PlateTone.w, PlateTone.w, d);
        a = saturate(a * a * (3 - 2 * a) + (hash(i.pos.xy) - .5) / 255);
    }
    else if (kind == 2) { a = saturate(.5 - d); line_ = a * saturate(2 + d); }
    else
    {
        // La fascia attraversa tutta la finestra e svanisce ai lati.
        float across = saturate(min(i.pos.x, Size.x - i.pos.x) / PlateTone.w);
        d = abs(p.y) - half_.y;
        a = saturate(.5 - d) * across * across * (3 - 2 * across);
        line_ = a * saturate(2 + d);
    }
    float3 tone = PlateTone.rgb * (kind == 1 ? 1 : lerp(1.10, .92, saturate(p.y / (half_.y * 2) + .5)));
    float4 c = float4(tone, 1) * a * PlateFx.y;
    float edge = line_ * PlateFx.w;
    return lerp(c, float4(lerp(Tint, 1, .15), 1) * saturate(PlateFx.y * 2) * (kind == 3 ? a : 1), edge);
}

// ---------------------------------------------------------------- cornice dell'overlay sbloccato

float4 FramePS(Full i) : SV_Target
{
    float2 edge = min(i.pos.xy, Size - i.pos.xy);
    float border = 1 - saturate(min(edge.x, edge.y) - 2);
    float corner = step(max(Size.x - i.pos.x, Size.y - i.pos.y), 22);
    float a = max(border * .9, max(corner * .55, .28));
    float3 c = lerp(float3(.05, .06, .09), float3(.62, .72, 1), max(border, corner));
    return float4(c * a, a);
}
