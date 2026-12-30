/* Parte comune a telefono e TV: collegamento con il PC, orologio e disegno del testo.
   Scritta per browser vecchi: niente moduli, Promise, fetch, let o funzioni a freccia. */
(function (root) {
  'use strict';

  var VERSION = 1;
  var TOLERANCE = 5000;      // ms senza notizie del PC prima di smettere di prevedere: come Protocol.Tolerance
  var QUIET = 1600;          // con la scena accesa arriva qualcosa ogni secondo: oltre, si cerca il PC
  var RETRY = 700;

  function now() { return performance.now(); }

  function send(socket, message) {
    if (!socket || socket.readyState !== 1) { return false; }
    message.v = VERSION;
    socket.send(JSON.stringify(message));
    return true;
  }

  /* Scarto tra l'orologio di questa pagina e quello del PC. Di ogni scambio si conosce il tempo di andata e ritorno:
     il più rapido è quello che sbaglia meno, quindi vale lui. */
  function Clock() {
    this.samples = [];
    this.offset = 0;
    this.known = false;
  }
  Clock.prototype.add = function (sent, received, at) {
    var i, best = null;
    this.samples.push({ trip: received - sent, offset: at - (sent + received) / 2 });
    if (this.samples.length > 12) { this.samples.shift(); }
    for (i = 0; i < this.samples.length; i++) { if (!best || this.samples[i].trip < best.trip) { best = this.samples[i]; } }
    this.offset = best.offset;
    this.trip = best.trip;
    this.known = this.samples.length >= 5;
  };
  Clock.prototype.reset = function () { this.samples = []; this.known = false; };

  /* Collegamento con il PC. "on" riceve: hello, message, end, ready (orologio pronto), link (vero o falso). */
  function Link(role, on) {
    var self = this, base = '/' + role, secure = location.protocol === 'https:';
    var address = (secure ? 'wss://' : 'ws://') + location.host + base + '/ws';
    var socket = null, probe = null, probeAt = -1e9, pings = {}, nextPing = 0, pingAt = -1e9, burst = 0, answered = false, openAt = now();
    var skew = Date.now() - now();

    self.clock = new Clock();
    self.session = null;
    self.seq = -1;
    self.heard = now();      // ultimo messaggio qualsiasi: dice se il collegamento è vivo, non se la scena è fresca
    self.trusted = false;
    self.busy = false;       // vero mentre la scena è accesa: il PC si fa sentire ogni secondo
    self.stopped = false;

    self.send = function (message) { return send(socket, message); };

    function drop() {
      var old = socket;
      socket = null;
      pings = {};
      if (old) { old.onopen = old.onmessage = old.onclose = old.onerror = null; try { old.close(); } catch (e) { } on.link(false); }
    }

    function ping() {
      var id = ++nextPing;
      pingAt = now();
      pings[id] = pingAt;
      if (!self.send({ type: 'ping', id: id })) { delete pings[id]; }
    }

    function open() {
      var mine;
      drop();
      try { mine = socket = new WebSocket(address); } catch (e) { socket = null; return; }
      answered = false;
      openAt = pingAt = now();
      mine.onmessage = function (e) { if (mine === socket) { receive(e.data); } };
      mine.onclose = mine.onerror = function () { if (mine === socket) { drop(); } };
    }

    /* Prima di un WebSocket si chiede al PC se c'è: i browser rallentano i WebSocket falliti, non le richieste semplici. */
    function look() {
      var request;
      if (probe || now() - probeAt < RETRY) { return; }
      probeAt = now();
      request = probe = new XMLHttpRequest();
      function done(ok) {
        if (request !== probe) { return; }
        probe = null;
        if (ok && !self.stopped && (!socket || silent())) { open(); }
      }
      request.open('GET', base + '/presente', true);
      request.timeout = 900;
      request.onload = function () { done(request.status === 204); };
      request.onerror = request.ontimeout = request.onabort = function () { done(false); };
      request.send();
    }

    function silent() { return !answered ? now() - openAt > 3000 : now() - self.heard > (self.busy ? QUIET : 18000); }

    function receive(text) {
      var m, sent, at = now();
      try { m = JSON.parse(text); } catch (e) { return; }
      if (!m || m.v !== VERSION) { return; }
      self.heard = at;
      answered = true;
      if (m.type === 'pong') {
        sent = pings[m.id];
        if (sent === undefined) { return; }
        delete pings[m.id];
        if (!self.trusted) { return; }                    // chi aspetta chiede solo se il PC c'è ancora
        self.clock.add(sent, at, m.at);
        if (burst > 0) { burst--; if (burst > 0) { setTimeout(ping, 30); } }
        if (self.clock.samples.length === 5) { on.ready(); }
        return;
      }
      if (m.type === 'end') { self.why = m.why; self.trusted = false; self.busy = false; self.stopped = m.why !== 'off'; on.end(m.why); if (self.stopped) { drop(); } return; }
      if (m.type === 'hello') {
        if (m.session !== self.session) { self.session = m.session; self.seq = -1; self.clock.reset(); }
        self.trusted = m.standing === 'trusted';
      }
      if (m.session !== self.session || m.seq <= self.seq) { return; }      // vecchio, o di una sessione finita
      self.seq = m.seq;
      if (m.type === 'hello') {
        on.link(true);
        on.hello(m);
        if (self.trusted) { burst = 8; ping(); if (self.clock.known) { on.ready(); } }
        return;
      }
      on.message(m);
    }

    /* La pagina torna attiva: si rilegge tutto dal PC. Mentre dormiva il suo orologio può essersi fermato. */
    self.wake = function () {
      var request = probe;
      if (self.stopped) { return; }
      self.clock.reset();
      skew = Date.now() - now();
      drop();
      if (request) { probe = null; request.abort(); }
      probeAt = -1e9;
      look();
    };
    self.again = function () { self.stopped = false; self.wake(); };

    setInterval(function () {
      var t = now(), drift = Date.now() - t - skew;
      if (self.stopped) { return; }
      if (Math.abs(drift) > 250) { skew += drift; if (socket) { self.wake(); return; } }   // sospensione, o ora del dispositivo cambiata
      if (!socket || silent()) { look(); return; }
      if (t - pingAt > (!self.trusted ? 6000 : self.busy ? 10000 : 15000)) { ping(); }
    }, 250);
    look();
  }

  /* ------------------------------------------------------------ scena */

  var LINGER = 700;          // quanto resta una frase finita, se dopo c'è un vuoto
  var BRIDGE = 2600;         // sotto questo vuoto la frase resta finché arriva la prossima

  function element(name, parent, type) {
    var e = document.createElement(type || 'div');
    e.className = name;
    if (parent) { parent.appendChild(e); }
    return e;
  }

  /* Disegna il testo dentro "box". Che cosa si vede dipende solo dalla posizione: dopo un salto non resta nulla di prima. */
  function Stage(box, link) {
    var self = this, ground = element('fondo', box), layers = [element('strato', box), element('strato', box)], label = element('etichetta', box);
    var front = 0, shown = null, scene = null, anchor = null, words = [], frame = 0, dark = true, told = -1e9, size = 1, trim = 0, w = 0, h = 0;

    self.lines = null;
    self.occurrence = -1;
    self.drawn = null;       // ultimo fotogramma: posizione, frase, istante. Lo leggono le prove
    box.className += ' scena';

    function position(t) {
      if (!anchor) { return 0; }
      var p = anchor.position;
      if (anchor.state === 'Playing') { p += (t + link.clock.offset - anchor.at) * anchor.rate; }
      return p + trim;
    }

    function find(lines, p) {
      var low = 0, high = lines.length - 1, found = -1, mid;
      while (low <= high) { mid = (low + high) >> 1; if (lines[mid].from <= p) { found = mid; low = mid + 1; } else { high = mid - 1; } }
      return found;
    }

    /* Indice della frase da mostrare; -1 niente, -2 il titolo, prima che cominci il testo. */
    function pick(p) {
      var lines = scene.lines, i = find(lines, p), next = lines[i + 1];
      if (i < 0) { return scene.title && next && next.from - p > 400 ? -2 : -1; }
      return p <= lines[i].to + LINGER || next && next.from - lines[i].to < BRIDGE ? i : -1;
    }

    function clear(e) { while (e.firstChild) { e.removeChild(e.firstChild); } }

    /* La misura del testo segue quella dello schermo e la scelta dell'utente, ma non esce mai dai bordi. */
    function fit(layer) {
      var room = h * 0.72, px = Math.min(w * 0.082, h * 0.17) * size, i;
      for (i = 0; i < 7; i++) {
        layer.style.fontSize = px.toFixed(1) + 'px';
        var tall = layer.inner.offsetHeight, wide = layer.inner.scrollWidth;
        if (tall <= room && wide <= layer.inner.offsetWidth + 1) { break; }
        px *= Math.max(0.6, Math.min(0.94, Math.min(room / tall, layer.inner.offsetWidth / wide)));
      }
    }

    function write(layer, index) {
      var line, text, i, word, part, lit, next;
      clear(layer);
      words = [];
      if (index === -1) { return; }
      layer.inner = element('blocco', layer);
      if (index === -2) {
        element('titolo', layer.inner).textContent = scene.title;
        if (scene.artist) { element('autore', layer.inner).textContent = scene.artist; }
        fit(layer);
        return;
      }
      line = scene.lines[index];
      text = element(line.words ? 'frase parole' : 'frase', layer.inner);
      if (!line.words) { text.textContent = line.text; }
      else {
        for (i = 0; i < line.words.length; i++) {
          word = line.words[i];
          part = element('parola', text, 'span');
          part.appendChild(document.createTextNode(word.text));
          lit = element('accesa', part, 'span');
          lit.setAttribute('aria-hidden', 'true');   /* la stessa parola, sopra: chi ascolta lo schermo la sente una volta */
          lit.textContent = word.text;
          words.push({ element: lit, from: word.from, to: word.to, share: -1 });
          if (!word.joined) { text.appendChild(document.createTextNode(' ')); }
        }
      }
      next = scene.lines[index + 1];
      if (next && next.from - line.to < 8000) { element('dopo', layer.inner).textContent = next.text; }
      fit(layer);
    }

    function show(index, cut) {
      var entering, leaving = layers[front];
      front = 1 - front;
      entering = layers[front];
      box.classList[cut ? 'add' : 'remove']('taglio');
      write(entering, index);
      if (cut) { clear(leaving); }
      void entering.offsetWidth;                          // la misura appena scritta deve valere prima della transizione
      entering.className = 'strato attivo';
      leaving.className = 'strato';
      shown = index;
    }

    function draw(t, cut) {
      var p = position(t), index = pick(p), i, share;
      if (index !== shown) { show(index, cut); }
      for (i = 0; i < words.length; i++) {
        share = Math.max(0, Math.min(1, (p - words[i].from) / Math.max(1, words[i].to - words[i].from)));
        share = Math.round(share * 1000) / 10;
        if (share !== words[i].share) { words[i].share = share; words[i].element.style.width = share + '%'; words[i].element.className = share > 0 && share < 100 ? 'accesa meta' : 'accesa'; }
      }
      self.drawn = { at: t, position: p, line: index, occurrence: self.occurrence };
    }

    /* Conta l'ultima notizia della scena, non un collegamento riaperto a metà. */
    function stale(t) { return t - told > TOLERANCE; }

    function loop() {
      frame = 0;
      var t = now();
      if (!scene || !anchor) { return; }
      if (stale(t)) { shade(true); return; }
      draw(t, false);
      if (anchor.state === 'Playing') { frame = requestAnimationFrame(loop); }
    }

    function shade(on) {
      if (on === dark) { return; }
      dark = on;
      box.classList[on ? 'remove' : 'add']('accesa-scena');
    }

    /* Uno stato dal PC, completo o solo una correzione. */
    self.update = function (m) {
      var other = m.occurrence !== self.occurrence, t = now(), before = scene && anchor ? position(t) : 0, resized;
      if (m.type === 'scene') {
        scene = m.lines ? { lines: m.lines, title: m.title, artist: m.artist } : null;
        self.lines = m.lines || null;
        label.textContent = m.label || '';
        box.classList[m.calm ? 'add' : 'remove']('calma');
        shown = null;
      }
      else if (other) { return; }                          // una correzione per una scena che non si ha
      told = t;
      self.occurrence = m.occurrence;
      resized = m.size !== size;
      size = m.size;
      trim = m.trim;
      anchor = { position: m.position, at: m.at, rate: m.rate, state: m.state };
      link.busy = true;
      if (!scene || m.state === 'None' || m.state === 'Lost') { shade(true); if (!scene) { self.wipe(); } return; }
      if (resized) { shown = null; }
      draw(t, other || dark || resized || m.type === 'scene' || Math.abs(position(t) - before) > 400);
      shade(false);
      if (!frame) { frame = requestAnimationFrame(loop); }
    };

    self.wipe = function () { clear(layers[0]); clear(layers[1]); words = []; shown = null; label.textContent = ''; };

    /* "Termina": lo schermo torna neutro e non conserva il testo. */
    self.off = function () {
      link.busy = false;
      scene = anchor = null;
      self.lines = null;
      self.occurrence = -1;
      shade(true);
      setTimeout(function () { if (!scene) { self.wipe(); } }, 700);
    };

    self.resize = function () {
      var r = box.getBoundingClientRect();
      if (r.width === w && r.height === h) { return; }
      w = r.width; h = r.height;
      if (scene && anchor && !dark) { shown = null; draw(now(), true); }
    };

    setInterval(function () {
      if (scene && stale(now())) { shade(true); }
      else if (scene && anchor && !dark && !frame && anchor.state === 'Playing') { frame = requestAnimationFrame(loop); }
    }, 250);
    window.addEventListener('resize', self.resize);
    self.resize();
  }

  /* ------------------------------------------------------------ simboli */

  var SHAPES = {
    stella: 'M50 4 61.8 38.2 98 38.8 69 60.5 79.8 95 50 74.3 20.2 95 31 60.5 2 38.8 38.2 38.2Z',
    cerchio: 'M50 6a44 44 0 1 0 0 88a44 44 0 1 0 0-88Z',
    quadrato: 'M12 12H88V88H12Z',
    triangolo: 'M50 8 96 90H4Z',
    rombo: 'M50 3 91 50 50 97 9 50Z',
    cuore: 'M50 92C20 68 6 52 6 33C6 18 17 8 30 8C39 8 46 13 50 20C54 13 61 8 70 8C83 8 94 18 94 33C94 52 80 68 50 92Z',
    croce: 'M35 6H65V35H94V65H65V94H35V65H6V35H35Z',
    esagono: 'M27 8H73L97 50 73 92H27L3 50Z'
  };

  function symbol(box, s) {
    var ns = 'http://www.w3.org/2000/svg', svg = document.createElementNS(ns, 'svg'), path = document.createElementNS(ns, 'path');
    svg.setAttribute('viewBox', '0 0 100 100');
    svg.setAttribute('role', 'img');
    svg.setAttribute('aria-label', s.name);
    path.setAttribute('d', SHAPES[s.shape] || SHAPES.cerchio);
    path.setAttribute('fill', s.color);
    svg.appendChild(path);
    box.appendChild(svg);
    return svg;
  }

  /* Quando la pagina torna in primo piano. Più eventi insieme contano una volta. */
  function onWake(action) {
    var last = -1e9;
    function go() { if (document.hidden || now() - last < 400) { return; } last = now(); action(); }
    document.addEventListener('visibilitychange', go);
    window.addEventListener('pageshow', function (e) { if (e.persisted) { go(); } });
    window.addEventListener('online', go);
  }

  root.Strofa = { Link: Link, Stage: Stage, symbol: symbol, element: element, onWake: onWake, now: now };
})(window);