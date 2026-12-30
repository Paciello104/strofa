/* Lo schermo: sfondo neutro, il simbolo mentre lo si associa, poi il testo. Nessun menu, nessun comando, nessun tasto intercettato. */
(function () {
  'use strict';
  var sign = document.getElementById('simbolo'), stage, link;

  function mark(symbol) {
    while (sign.firstChild) { sign.removeChild(sign.firstChild); }
    if (symbol) { Strofa.symbol(sign, symbol); Strofa.element('nome', sign).textContent = symbol.name; }
    sign.className = symbol ? 'visibile' : '';
  }

  function able() {
    if (!link.trusted || !link.clock.known) { return; }
    var dense = window.devicePixelRatio || 1;
    link.send({ type: 'able', ok: true, w: Math.round(window.innerWidth * dense), h: Math.round(window.innerHeight * dense), screenW: Math.round(screen.width * dense), screenH: Math.round(screen.height * dense) });
  }

  link = new Strofa.Link('tv', {
    hello: function (m) { mark(m.standing === 'asking' ? m.symbol : null); if (!link.trusted) { stage.off(); } },
    ready: able,
    link: function () { },
    end: function () { mark(null); stage.off(); },
    message: function (m) {
      if (m.type === 'dark') { stage.off(); return; }
      if (m.type !== 'scene' && m.type !== 'tick') { return; }
      var ok = true;
      try { stage.update(m); } catch (e) { ok = false; }
      if (m.type === 'scene') { link.send({ type: 'loaded', ok: ok && !!stage.lines, revision: m.revision }); }
    }
  });
  stage = new Strofa.Stage(document.getElementById('scena'), link);
  window.addEventListener('resize', able);
  Strofa.onWake(link.wake);
  window.strofa = { link: link, stage: stage };
})();