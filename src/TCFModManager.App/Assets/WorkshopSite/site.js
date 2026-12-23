// The Workshop (Experimental) tab's script: SSPTMM's colours, and its buttons beside mods and addons.
// It looks at the addresses of their links and the numbers of the versions listed, and at nothing else
// on the page. It requests nothing, and tells SSPTMM only those numbers and which button was clicked.
(() => {
  if (window !== window.top || location.protocol !== 'https:' || location.hostname !== 'sp-mod.com') return;
  const host = window.chrome?.webview;
  if (!host) return;

  // Taken before any of the page's own scripts run. The key goes with each message and is nowhere the
  // page can read it, so SSPTMM knows this script's messages from the page's.
  const key = /*KEY*/'';
  const post = host.postMessage.bind(host);
  // No prototype: a toJSON the page put on every object would be handed this one, key and all.
  const send = (action, ids, of = 'mod') => post({ __proto__: null, key, action, of, ids });

  const words = /*WORDS*/{};
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(/*CSS*/'');
  const restyle = () => {
    if (!document.adoptedStyleSheets.includes(sheet)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
  };
  restyle();

  const states = new Map(); // what SSPTMM said of each, by "mod/1" or "addon/1"
  const have = new Map();   // the version installed of each mod
  const asked = new Set();  // asked about, and not answered yet
  let wanted = new Set();
  let menuOpen = false;

  const itemOf = (url) => {
    const match = url.hostname === location.hostname ? /^\/((mod|addon)\/([1-9]\d{0,8}))(?:\/|$)/.exec(url.pathname) : null;
    return match ? { name: match[1], of: match[2], id: Number(match[3]) } : null;
  };

  const buttons = () => document.querySelectorAll('button.ssptmm');
  const split = (name) => { const [of, id] = name.split('/'); return { of, id: Number(id) }; };

  const draw = (button) => {
    const { item, act, version } = button.dataset;
    const state = states.get(item) ?? '';
    let word = act === 'main' ? state : act;
    if (act === 'version' && state && state !== 'none') word = have.get(item) === Number(version) ? 'installed' : 'switch';
    if (button.dataset.state === state && button.dataset.word === word) return;
    button.dataset.state = state;
    button.dataset.word = word;
    const text = words[word] ?? '';
    button.title = act === 'quick' ? text : '';
    button.ariaLabel = act === 'quick' ? text : null;
    button.textContent = act === 'quick' ? '\uE721' : text;
    button.disabled = state === 'busy' || word === 'installed';
  };

  const drawAll = () => buttons().forEach(draw);

  const ask = (names) => {
    for (const of of ['mod', 'addon']) {
      const ids = names.map(split).filter((one) => one.of === of).map((one) => one.id);
      for (let from = 0; from < ids.length; from += 500) {
        const some = ids.slice(from, from + 500);
        some.forEach((id) => asked.add(of + '/' + id));
        send('states', some, of);
      }
    }
  };

  // Listened for on the document: going back, the site puts a page together again from its text, and
  // a button that listened for itself would come back deaf.
  document.addEventListener('click', (event) => {
    const button = event.target instanceof Element ? event.target.closest('button.ssptmm') : null;
    if (!button) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    if (!event.isTrusted || button.disabled) return;

    const { item, act, state, version } = button.dataset;
    const { of, id } = split(item ?? '');
    if (!id || !state || state === 'hidden') return;

    if (act === 'main') {
      const action = { none: 'subscribe', update: 'update', subscribed: 'open' }[state];
      if (!action) return;
      if (action === 'subscribe') { states.set(item, 'busy'); drawAll(); }
      send(action, [id], of);
    } else if (act === 'quick') {
      // The page's mods in order, for Quick View's arrows.
      const row = [...document.querySelectorAll('button.ssptmm[data-act="quick"]')].filter((one) => one.dataset.state !== 'hidden');
      send('quick', [id, ...new Set(row.map((one) => split(one.dataset.item).id))].slice(0, 500));
    } else if (act === 'version') {
      send('version', [id, Number(version)]);
    } else if (act === 'remove') {
      send('unsubscribe', [id]);
    } else {
      send(act, [id]);
    }
  }, true);

  // SSPTMM's right-click menu is a window of its own over the page: a click beside it closes it.
  for (const kind of ['pointerdown', 'wheel', 'keydown']) {
    document.addEventListener(kind, (event) => {
      if (menuOpen && event.isTrusted) { menuOpen = false; send('away', []); }
    }, { capture: true, passive: true });
  }

  const put = (parent, before, item, kind, act = 'main', version = '') => {
    if (!parent || !item) return;
    let button = [...parent.children].find((child) => child.dataset?.ssptmm === kind);
    if (!button) {
      button = document.createElement('button');
      button.type = 'button';
      button.className = 'ssptmm ' + kind;
      button.dataset.ssptmm = kind;
      button.dataset.act = act;
      parent.insertBefore(button, before);
    }
    if (button.dataset.item !== item.name || button.dataset.version !== String(version)) {
      button.dataset.item = item.name;
      button.dataset.version = String(version);
      delete button.dataset.word;
    }
    draw(button);
    if (!states.has(item.name) && !asked.has(item.name)) wanted.add(item.name);
  };

  // A page's own buttons, over its Download: one box for a wide window and one for a narrow.
  const putBox = (block, item) => {
    const kind = block.classList.contains('lg:block') ? 'ssptmm-box ssptmm-wide' : 'ssptmm-box';
    let box = [...block.parentElement.children].find((child) => child.dataset.ssptmm === kind);
    if (!box) {
      box = document.createElement('div');
      box.className = kind;
      box.dataset.ssptmm = kind;
      block.parentElement.insertBefore(box, block);
    }
    put(box, null, item, 'ssptmm-page');
    if (item.of !== 'mod') return;
    put(box, null, item, 'ssptmm-remove', 'remove');
    put(box, null, item, 'ssptmm-download', 'download');
    put(box, null, item, 'ssptmm-collect', 'collect');
  };

  const place = () => {
    restyle();
    wanted = new Set();

    // Tiles: Mods, the front page, an author's mods.
    for (const card of document.querySelectorAll('.mod-list-component')) {
      const link = [...card.children].find((child) => child.tagName === 'A');
      const item = link && itemOf(link);
      put(card, null, item, 'ssptmm-card');
      put(card, null, item, 'ssptmm-quick', 'quick');
    }

    // Addons, listed on a mod's page or an author's.
    for (const card of document.querySelectorAll('.addon-list-component')) {
      const link = card.querySelector('a[href*="/addon/"]');
      if (link) put(card, null, itemOf(link), 'ssptmm-addon');
    }

    // Rows: a collection's mods and their addons.
    for (const link of document.querySelectorAll('main a.truncate:is([href*="/mod/"], [href*="/addon/"])')) {
      put(link.closest('.flex.items-start, .flex.items-center.gap-3'), null, itemOf(link), 'ssptmm-row');
    }

    // A mod's or an addon's own page.
    const page = itemOf(location);
    if (page) {
      for (const download of document.querySelectorAll('main button.h-20.bg-cyan-700')) {
        const block = download.closest('.lg\\:block, .lg\\:hidden');
        if (block?.parentElement) putBox(block, page);
      }

      // Its Versions tab: each is marked with the mod's number and its own.
      for (const row of document.querySelectorAll('[wire\\:key^="mod-show-version-"]')) {
        const match = /^mod-show-version-(\d{1,9})-([1-9]\d{0,8})$/.exec(row.getAttribute('wire:key'));
        if (match && page.name === 'mod/' + match[1]) put(row.querySelector('.border-b-2'), null, page, 'ssptmm-version', 'version', match[2]);
      }
    }

    if (wanted.size) ask([...wanted]);
  };

  host.addEventListener('message', ({ data }) => {
    if (data?.kind === 'states') {
      for (const [id, state] of Object.entries(data.states)) {
        const name = data.of + '/' + id;
        states.set(name, state);
        asked.delete(name);
        if (data.have[id]) have.set(name, data.have[id]); else have.delete(name);
      }
      drawAll();
    } else if (data?.kind === 'failed') {
      // The catalog could not be loaded: asked again in a minute, when SSPTMM tries it again.
      for (const id of data.ids) asked.delete(data.of + '/' + id);
      setTimeout(later, 60_000);
    } else if (data?.kind === 'look') {
      sheet.replaceSync(data.css);
    } else if (data?.kind === 'menu') {
      menuOpen = true;
    } else if (data?.kind === 'changed') {
      // Something was subscribed or removed. The buttons stay as they are until the answer comes.
      const shown = new Set([...buttons()].map((button) => button.dataset.item));
      for (const name of [...states.keys()]) if (!shown.has(name)) states.delete(name);
      if (shown.size) ask([...shown]);
    }
  });

  // The site changes pages without loading a new one, and fills some in late.
  let waiting = 0;
  const later = () => { waiting ||= setTimeout(() => { waiting = 0; place(); }, 80); };
  new MutationObserver(later).observe(document, { childList: true, subtree: true });
  document.addEventListener('DOMContentLoaded', place);
})();
