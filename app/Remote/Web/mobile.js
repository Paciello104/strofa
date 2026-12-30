/* Il telecomando. Non decide nulla da solo: manda un comando al PC e mostra lo stato che il PC risponde. */
(function () {
  'use strict';
  function $(id) { return document.getElementById(id); }
  function show(e, on) { e.classList[on ? 'remove' : 'add']('nascosto'); }
  function empty(e) { while (e.firstChild) { e.removeChild(e.firstChild); } }

  var status = null, preview = true, sliding = 0, link, stage;
  var TRIM = 20;

  function button(parent, text, action, kind) {
    var b = Strofa.element(kind || '', parent, 'button');
    b.type = 'button';
    b.textContent = text;
    b.onclick = action;
    return b;
  }

  /* ------------------------------------------------ prima dell'autorizzazione */

  function waiting(symbol, text, again) {
    show($('attesa'), true);
    show($('telecomando'), false);
    $('istruzioni').textContent = text;
    empty($('segno'));
    $('nome').textContent = symbol ? symbol.name : '';
    if (symbol) { Strofa.symbol($('segno'), symbol); }
    show($('ancora'), !!again);
    $('ancora').onclick = again || null;
  }

  function hello(m) {
    if (m.standing === 'trusted') { show($('attesa'), false); show($('telecomando'), true); stage.resize(); return; }
    status = late = null;
    stage.off();
    if (m.standing === 'asking') { waiting(m.symbol, 'Sul PC apri Strofa, poi «Overlay e OBS» e «Rete locale». Autorizza questo telefono solo se vedi lo stesso simbolo.'); }
    else { waiting(null, 'La richiesta è scaduta senza risposta.', function () { link.send({ type: 'again' }); }); }
  }

  function ended(why) {
    stage.off();
    status = null;
    if (why === 'off') { waiting(null, 'Strofa sul PC è chiusa, oppure la rete locale è spenta. Quando torna, questa pagina si ricollega da sola.'); return; }
    waiting(null, { refused: 'Sul PC la richiesta è stata rifiutata.', revoked: 'L’autorizzazione di questo telefono è stata tolta.', expired: 'L’autorizzazione è scaduta.', replaced: 'Strofa è aperta in un’altra pagina di questo telefono.' }[why] || 'Collegamento chiuso dal PC.', function () { link.again(); });
  }

  /* ------------------------------------------------ telecomando */

  var STATES = { Playing: 'In riproduzione', Paused: 'In pausa', Lost: 'Il PC non sente più la sorgente', None: 'Nessun brano' };

  function describe(s) {
    if (s.status === 'closed') { return [s.chosen ? 'Non disponibile. Riprende quando la pagina torna' : 'Associata, ma la pagina è chiusa', 'assente']; }
    if (s.status === 'showing') { return ['In visualizzazione', 'acceso']; }
    if (s.status === 'ready') { return [s.chosen ? 'Pronta, sto caricando la scena' : 'Pronta', '']; }
    return ['Ricevitore aperto, si sta preparando', ''];
  }

  function head(parent, symbol, name, text, kind) {
    var row = Strofa.element('testa', parent), box;
    Strofa.symbol(row, symbol);
    box = Strofa.element('', row);
    Strofa.element('', box, 'strong').textContent = name;
    Strofa.element(kind || '', box, 'span').textContent = text;
  }

  function ask(a) {
    var card = Strofa.element('scheda', $('richieste')), row;
    head(card, a.symbol, a.name, 'Vedi questo simbolo sulla TV?');
    row = Strofa.element('comandi', card);
    button(row, 'Associa', function () { link.send({ type: 'answer', target: a.id, ok: true }); }, 'primo');
    button(row, 'Rifiuta', function () { link.send({ type: 'answer', target: a.id, ok: false }); });
  }

  function screenCard(s) {
    var card = Strofa.element('scheda', $('schermi')), state = describe(s), text = state[0], row, trim, value;
    if (s.status !== 'closed' && s.w) { text += ' · ' + s.w + '×' + s.h; }
    head(card, s.symbol, s.name, text, state[1]);
    row = Strofa.element('comandi', card);
    if (s.chosen) { button(row, 'Termina su questa TV', function () { link.send({ type: 'stop', target: s.id }); }, 'primo'); }
    else { button(row, 'Mostra', function () { link.send({ type: 'show', target: s.id }); }, 'primo').disabled = s.status !== 'ready'; }
    button(row, 'Rimuovi', function () { link.send({ type: 'revoke', target: s.id }); });
    trim = Strofa.element('riga', card);
    Strofa.element('', trim, 'span').textContent = 'Anticipo del testo';
    row = Strofa.element('passi', trim);
    /* Due tocchi veloci devono sommarsi anche se il PC non ha ancora risposto al primo. */
    function shift(by) { s.trim = Math.max(-500, Math.min(500, s.trim + by)); value.textContent = s.trim + ' ms'; link.send({ type: 'trim', target: s.id, value: s.trim }); }
    button(row, '−', function () { shift(-TRIM); }, 'quadro').setAttribute('aria-label', 'Ritarda il testo su ' + s.name);
    value = Strofa.element('valore', row, 'span');
    value.textContent = s.trim + ' ms';
    button(row, '+', function () { shift(TRIM); }, 'quadro').setAttribute('aria-label', 'Anticipa il testo su ' + s.name);
    if (s.status !== 'closed' && s.screenH && s.h < s.screenH * 0.97) { Strofa.element('', card, 'small').textContent = 'La barra del browser occupa parte dello schermo. Il testo usa lo spazio che resta: lo schermo intero, se il browser della TV lo permette, si attiva solo dal suo telecomando.'; }
  }

  /* Le schede si rifanno a ogni notizia del PC. Non mentre un dito è su un pulsante: il tocco andrebbe perso. */
  var held = -1e9, late = null;
  function hold() { held = Strofa.now(); }
  function release() { setTimeout(function () { var m = late; held = -1e9; late = null; if (m) { render(m); } }, 120); }
  document.addEventListener('touchstart', hold);
  document.addEventListener('mousedown', hold);
  document.addEventListener('touchend', release);
  document.addEventListener('touchcancel', release);
  document.addEventListener('mouseup', release);

  function render(m) {
    if (Strofa.now() - held < 3000) { late = m; return; }
    var i, focus = document.activeElement && document.activeElement.getAttribute('aria-label');
    status = m;
    $('titolo').textContent = m.title ? m.title + (m.label ? ' · ' + m.label : '') : m.blocked ? 'Il brano resta sul PC' : 'Nessuna scena';
    $('stato').textContent = m.blocked ? 'In questa fase agli schermi arrivano solo il brano di prova e la simulazione.' : m.title ? STATES[m.state] : 'Sul PC apri il brano di prova o avvia la simulazione.';
    empty($('richieste'));
    empty($('schermi'));
    for (i = 0; i < m.asks.length; i++) { ask(m.asks[i]); }
    for (i = 0; i < m.screens.length; i++) { screenCard(m.screens[i]); }
    show($('vuoto'), !m.asks.length && !m.screens.length);
    if (Strofa.now() - sliding > 600) { $('misura').value = Math.round(m.size * 100); percent(); }
    if (focus) { var all = document.querySelectorAll('[aria-label]'); for (i = 0; i < all.length; i++) { if (all[i].getAttribute('aria-label') === focus) { all[i].focus(); break; } } }
  }

  function percent() { $('percento').textContent = $('misura').value + '%'; }

  function setPreview(on) {
    preview = on;
    $('mostra-anteprima').setAttribute('aria-checked', on ? 'true' : 'false');
    show($('anteprima'), on);
    if (on) { stage.resize(); } else { stage.off(); }
    if (link.trusted && link.clock.known) { link.send({ type: 'preview', ok: on }); }
  }

  link = new Strofa.Link('mobile', {
    hello: hello,
    ready: function () { if (preview) { link.send({ type: 'preview', ok: true }); } },
    link: function (on) { $('collegamento').textContent = on ? 'Collegato al PC' : 'Cerco il PC…'; $('collegamento').className = on ? '' : 'perso'; },
    end: ended,
    message: function (m) {
      if (m.type === 'status') { render(m); }
      else if ((m.type === 'scene' || m.type === 'tick') && preview) { stage.update(m); }
    }
  });
  stage = new Strofa.Stage($('anteprima'), link);

  $('mostra-anteprima').onclick = function () { setPreview(!preview); };
  /* Mentre si trascina bastano dieci comandi al secondo; l'ultimo valore parte sempre. */
  var pending = 0;
  function resize() { pending = 0; link.send({ type: 'size', value: $('misura').value / 100 }); }
  $('misura').oninput = $('misura').onchange = function () { sliding = Strofa.now(); percent(); if (!pending) { pending = setTimeout(resize, 100); } };
  $('indirizzo').textContent = location.protocol + '//' + location.host + '/tv';
  $('note').textContent = (location.protocol === 'https:' ? '' : 'Prova isolata: il collegamento non è cifrato, quindi agli schermi arrivano solo contenuti di prova e da qui non si comanda il lettore. ')
    + 'Puoi bloccare o spegnere il telefono: le TV ricevono la scena direttamente dal PC.';
  percent();
  Strofa.onWake(link.wake);
  window.strofa = { link: link, stage: stage };
})();