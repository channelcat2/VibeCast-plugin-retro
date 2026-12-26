// Moves around in the page of a guide with the buttons of a remote, and says where in it one is.
(() => {
  if (top !== window || window.vibecastGuide) return;
  // Only the text of the guide counts. The bars of the site beside it stay on the screen while the text moves, and would always be the first in view.
  const parts = () => [...(document.querySelector('#mw-content-text,main,article') ?? document).querySelectorAll('h1,h2,h3,h4,p,li,tr,pre,dd,img')];
  let link = null, still = 0, moved = false, wait = 0;

  // The first piece of the page that is in view, and how much of it is above the screen. That stays right with other letters or a wider screen.
  function where() {
    if (scrollY < 4) return { at: 0, part: 0 };
    const all = parts();
    for (let i = 0; i < all.length; i++) {
      const b = all[i].getBoundingClientRect();
      if (b.height > 0 && b.bottom > 2) return { at: i, part: Math.min(1, Math.max(0, -b.top / b.height)) };
    }
    return { at: 0, part: 0 };
  }
  const tell = () => window.chrome?.webview?.postMessage(where());
  function put(at, part) {
    const e = parts()[at];
    if (!e || at === 0 && part === 0) return;
    const b = e.getBoundingClientRect();
    scrollTo({ top: scrollY + b.top + part * b.height, behavior: 'instant' });
  }

  function mark(e) {
    if (link) link.classList.remove('vibecast-link');
    link = e;
    if (link) link.classList.add('vibecast-link');
  }
  const seen = e => {
    const b = e.getBoundingClientRect();
    return b.width > 3 && b.height > 3 && b.bottom > 8 && b.top < innerHeight - 8 && b.right > 0 && b.left < innerWidth && e.checkVisibility({ checkVisibilityCSS: true, checkOpacity: true });
  };
  function step(way) {
    const all = [...document.querySelectorAll('a[href],button,[role=button],input[type=submit]')].filter(seen);
    let i = all.indexOf(link);
    // The text comes first, before the bars of the site around it.
    if (i < 0) { i = all.findIndex(e => e.closest('#mw-content-text,main,article')); if (i >= 0) return mark(all[i]); }
    mark(all[i < 0 ? way > 0 ? 0 : all.length - 1 : Math.min(all.length - 1, Math.max(0, i + way))] ?? null);
  }

  window.vibecastGuide = {
    where,
    // Pictures that arrive late push the text down, so the place is found again until somebody moves.
    go(at, part) {
      still = Date.now() + 4000;
      moved = false;
      const again = () => { if (moved || Date.now() > still) return; put(at, part); setTimeout(again, 250); };
      again();
    },
    scroll(screens) {
      moved = true;
      scrollBy({ top: innerHeight * screens, behavior: 'smooth' });
      if (link) setTimeout(() => { if (link && !seen(link)) mark(null); }, 450);
    },
    link(way) { step(way); },
    press() { if (link && seen(link)) { moved = true; link.click(); return true; } return false; },
  };
  for (const e of ['wheel', 'mousedown', 'touchstart']) addEventListener(e, () => { moved = true; }, { passive: true, capture: true });
  addEventListener('scroll', () => { clearTimeout(wait); wait = setTimeout(tell, 300); }, { passive: true });
  addEventListener('DOMContentLoaded', () => {
    const s = document.createElement('style');
    s.textContent = '.vibecast-link{outline:4px solid #e5a00d!important;outline-offset:3px!important;border-radius:4px!important}';
    document.head.append(s);
  });
})();
