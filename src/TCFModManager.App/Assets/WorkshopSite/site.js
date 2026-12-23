// The Workshop (Experimental) tab's script: SSPTMM's colours, and its Subscribe buttons beside mods.
// It looks at the addresses of mod links and at nothing else on the page. It requests nothing, and
// tells SSPTMM only the numbers of the mods shown and which button was clicked.
(() => {
  if (window !== window.top || location.protocol !== 'https:' || location.hostname !== 'sp-mod.com') return;
  const host = window.chrome?.webview;
  if (!host) return;

  // Taken before any of the page's own scripts run. The key goes with each message and is nowhere the
  // page can read it, so SSPTMM knows this script's messages from the page's.
  const key = /*KEY*/'';
  const post = host.postMessage.bind(host);
  const send = (action, ids) => post({ key, action, ids });

  const words = /*WORDS*/{};
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(/*CSS*/'');
  const restyle = () => {
    if (!document.adoptedStyleSheets.includes(sheet)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
  };
  restyle();

  const states = new Map(); // what SSPTMM said of each mod
  const asked = new Set();  // asked about, and not answered yet
  let wanted = new Set();

  const idOf = (url) => {
    const match = url.hostname === location.hostname ? /^\/mod\/(\d{1,9})(?:\/|$)/.exec(url.pathname) : null;
    return match ? Number(match[1]) : 0;
  };

  const draw = (button) => {
    const state = states.get(Number(button.dataset.mod)) ?? '';
    if (button.dataset.state === state) return;
    button.dataset.state = state;
    button.textContent = words[state] ?? '';
    button.disabled = state === 'busy';
  };

  const drawAll = () => document.querySelectorAll('button.ssptmm').forEach(draw);

  const ask = (ids) => {
    for (let from = 0; from < ids.length; from += 500) {
      const some = ids.slice(from, from + 500);
      some.forEach((id) => asked.add(id));
      send('states', some);
    }
  };

  // Listened for on the document: going back, the site puts a page together again from its text, and
  // a button that listened for itself would come back deaf.
  document.addEventListener('click', (event) => {
    const button = event.target instanceof Element ? event.target.closest('button.ssptmm') : null;
    if (!button) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    const id = Number(button.dataset.mod);
    const action = { none: 'subscribe', update: 'update', subscribed: 'open' }[button.dataset.state];
    if (!event.isTrusted || !id || !action) return;
    if (action === 'subscribe') { states.set(id, 'busy'); drawAll(); }
    send(action, [id]);
  }, true);

  const put = (parent, before, id, kind) => {
    if (!parent || !id) return;
    let button = [...parent.children].find((child) => child.dataset?.ssptmm === kind);
    if (!button) {
      button = document.createElement('button');
      button.type = 'button';
      button.className = 'ssptmm ' + kind;
      button.dataset.ssptmm = kind;
      parent.insertBefore(button, before);
    }
    if (button.dataset.mod !== String(id)) { button.dataset.mod = String(id); delete button.dataset.state; }
    draw(button);
    if (!states.has(id) && !asked.has(id)) wanted.add(id);
  };

  const place = () => {
    restyle();
    wanted = new Set();

    // Tiles: Mods, the front page, an author's mods.
    for (const card of document.querySelectorAll('.mod-list-component')) {
      const link = [...card.children].find((child) => child.tagName === 'A');
      if (link) put(card, null, idOf(link), 'ssptmm-card');
    }

    // Rows: a collection's mods.
    for (const link of document.querySelectorAll('main a.truncate[href*="/mod/"]')) {
      put(link.closest('.flex.items-start'), null, idOf(link), 'ssptmm-row');
    }

    // A mod's own page: over each of its Download buttons - one for a wide window, one for a narrow.
    const page = idOf(location);
    if (page) {
      for (const download of document.querySelectorAll('main button.h-20.bg-cyan-700')) {
        const block = download.closest('.lg\\:block, .lg\\:hidden');
        if (block?.parentElement) put(block.parentElement, block, page, block.classList.contains('lg:block') ? 'ssptmm-page ssptmm-wide' : 'ssptmm-page');
      }
    }

    if (wanted.size) ask([...wanted]);
  };

  host.addEventListener('message', ({ data }) => {
    if (data?.kind === 'states') {
      for (const [id, state] of Object.entries(data.states)) { states.set(Number(id), state); asked.delete(Number(id)); }
      drawAll();
    } else if (data?.kind === 'failed') {
      // The catalog could not be loaded: asked again in a minute, when SSPTMM tries it again.
      for (const id of data.ids) asked.delete(id);
      setTimeout(later, 60_000);
    } else if (data?.kind === 'look') {
      sheet.replaceSync(data.css);
    } else if (data?.kind === 'changed') {
      // Something was subscribed or removed. The buttons stay as they are until the answer comes.
      const shown = new Set([...document.querySelectorAll('button.ssptmm')].map((button) => Number(button.dataset.mod)));
      for (const id of [...states.keys()]) if (!shown.has(id)) states.delete(id);
      if (shown.size) ask([...shown]);
    }
  });

  // The site changes pages without loading a new one, and fills some in late.
  let waiting = 0;
  const later = () => { waiting ||= setTimeout(() => { waiting = 0; place(); }, 80); };
  new MutationObserver(later).observe(document, { childList: true, subtree: true });
  document.addEventListener('DOMContentLoaded', place);
})();
