// The Workshop (Experimental) tab's script: SSPTMM's colours, and its buttons beside mods and addons.
// It looks at the addresses of their links and the numbers of the versions listed, and at nothing else
// on the page. It requests nothing, and tells SSPTMM only those numbers and which button was clicked.
// Scrolling to the end of a list presses the site's own Next, once, and keeps what was shown before it.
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

  // Mods you have, left out of the lists: the box over the page says whether.
  const hiding = new CSSStyleSheet();
  let hides = false;
  const hideOwned = (on) => {
    // Tiles that go make the page shorter, which scrolls it: not the user's doing.
    if (on || hides) quiet = performance.now() + 500;
    hides = on;
    hiding.replaceSync(on ? 'div:has(> section[aria-labelledby="filter-heading"]) .grid > div:has(> .mod-list-component > .ssptmm-card:is([data-state="subscribed"], [data-state="update"])) { display: none; }' : '');
    if (!document.adoptedStyleSheets.includes(hiding)) document.adoptedStyleSheets = [...document.adoptedStyleSheets, hiding];
  };

  const states = new Map(); // what SSPTMM said of each, by "mod/1" or "addon/1"
  const have = new Map();   // the version installed of each mod
  const asked = new Set();  // asked about, and not answered yet
  const abouts = new Map(); // what SSPTMM's catalog says of a mod, for the card beside a tile
  let queue = {};           // how far each download is, in words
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
    const going = act === 'main' ? queue[item] : undefined;
    if (going) word = 'queue ' + going;
    if (button.dataset.state === state && button.dataset.word === word) return;
    button.dataset.state = state;
    button.dataset.word = word;
    const text = going ?? words[word] ?? '';
    button.title = act === 'quick' ? text : '';
    button.ariaLabel = act === 'quick' ? text : null;
    button.textContent = act === 'quick' ? '\uE721' : text;
    button.disabled = state === 'busy' || word === 'installed' || Boolean(going);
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
    if (!(event.target instanceof Element)) return;
    hideCard();
    if (event.isTrusted && event.target.closest('.ssptmm-more')) { more(true); return; }
    if (event.isTrusted && event.target.matches('.user-markdown img') && !event.target.closest('a')) { view(event.target); return; }

    const button = event.target.closest('button.ssptmm');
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
      const row = [...document.querySelectorAll('button.ssptmm[data-act="quick"]')].filter((one) => one.dataset.state !== 'hidden' && one.getClientRects().length);
      const ids = [...new Set(row.map((one) => split(one.dataset.item).id))];
      const from = Math.max(0, ids.indexOf(id) - 200);
      send('quick', [id, ...ids.slice(from, from + 400)]);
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

    const about = abouts.get(item.id);
    if (!about) { askAbout(item.id); return; }
    let lines = box.querySelector('.ssptmm-lines');
    if (!lines) { lines = document.createElement('div'); lines.className = 'ssptmm-lines'; box.append(lines); }
    const said = about.page.join('\n');
    if (lines.dataset.said !== said) { lines.dataset.said = said; fill(lines, about.page); }
  };

  const fill = (parent, texts, kind = 'div') => parent.replaceChildren(...texts.map((text) => {
    const line = document.createElement(kind);
    line.textContent = text;
    return line;
  }));

  // ---------------------------------------------------------------- lists without pages

  const CARDS = ['mod-index-', 'mod-recently-updated-', 'user-show-mod-card-', 'user-lists-card-', 'list-index-card-']
    .map((start) => `[wire\\:key^="${start}"]`).join();
  const MOST = 1000; // tiles on one page; HUNCH - from there on the site's own pages take over
  const lists = new Map(); // by the number the site gives each part of its page
  const partOf = (element) => element.closest('[wire\\:id]');
  const numberOf = (part) => part?.getAttribute('wire:id') ?? '';
  const gridsNow = () => new Set([...document.querySelectorAll(CARDS)].map((card) => card.parentElement));
  const pager = (part, call) => [...part.querySelectorAll(`button[wire\\:click^="${call}"]`)].find((one) => partOf(one) === part && !one.disabled);

  // A tile kept after the site has moved on: the same picture and links, and none of what makes it
  // a live piece of the site's page.
  const copyOf = (card) => {
    const copy = card.cloneNode(true);
    copy.dataset.key = card.getAttribute('wire:key');
    copy.querySelectorAll('ui-dropdown, ui-menu, [popover]').forEach((one) => one.remove());
    for (const one of [copy, ...copy.querySelectorAll('*')]) {
      for (const { name } of [...one.attributes]) if (/^(wire:(?!navigate)|x-|@|:)/.test(name)) one.removeAttribute(name);
    }
    return copy;
  };

  const append = (list, grid) => {
    const had = new Set([...list.box.children].map((one) => one.dataset.key));
    const fresh = [...grid.children].filter((card) => card.matches(CARDS) && !had.has(card.getAttribute('wire:key'))).map(copyOf);
    list.box.querySelector('.ssptmm-more').before(...fresh);
  };

  const say = (list, word) => {
    const button = list.box?.querySelector('.ssptmm-more');
    if (!button) return;
    button.textContent = words[word] ?? '';
    button.disabled = word !== 'more';
    button.hidden = !word;
  };

  const drop = (list) => {
    clearTimeout(list.waiting);
    clearTimeout(list.timer);
    list.waiting = 0;
    list.restart = false;
    list.box?.remove();
    list.box = null;
    if (list.back) { quiet = performance.now() + 500; scrollTo({ top: spot = 0, behavior: 'instant' }); }
    list.back = false;
  };

  // Run on every change of the page, before it is drawn: the site takes out what it did not put there.
  const keep = () => {
    const grids = gridsNow();
    const live = new Set();
    for (const grid of grids) {
      const id = numberOf(partOf(grid));
      if (!id || live.has(id) || grid.closest('.ssptmm-kept')) continue;
      live.add(id);

      const sign = [...grid.children].map((card) => card.getAttribute('wire:key')).join();
      const there = grid.parentElement.querySelector(':scope > .ssptmm-kept');
      let list = lists.get(id);
      if (!list || (there && there !== list.box)) {
        // New, or put together again from its text on the way back.
        list = { box: there, sign, waiting: 0, back: false };
        lists.set(id, list);
        say(list, '');
        continue;
      }

      if (list.sign !== sign) {
        list.sign = sign;
        const ours = list.waiting && !list.back;
        if (ours && !list.restart) {
          clearTimeout(list.waiting);
          list.waiting = 0;
          append(list, grid);
          say(list, '');
        } else if (ours) {
          // A filter was changed while this was on its way. Once the site has its new buttons ready.
          clearTimeout(list.waiting);
          list.waiting = 0;
          list.restart = false;
          queueMicrotask(() => {
            if (!rewind(list, partOf(grid))) setTimeout(() => { if (!rewind(list, partOf(grid))) drop(list); }, 0);
          });
        } else {
          drop(list);
        }
      }

      if (list.box && list.box.parentElement !== grid.parentElement) {
        grid.parentElement.append(list.box);
        if (focused?.isConnected && document.activeElement === document.body) focused.focus({ preventScroll: true });
        if (!moving && scrollY !== spot) { quiet = performance.now() + 500; scrollTo({ top: spot, behavior: 'instant' }); }
      }
    }

    for (const [id, list] of lists) {
      if (live.has(id)) continue;
      drop(list);
      lists.delete(id);
    }
  };

  // The site writes the page's number into the address, and into what the browser keeps with each step
  // back. Here it is one long page: neither has it, and Back leaves the list instead of walking through
  // its pages.
  const PAGE = /^(?:page|(?!per)\w+Page)$/;
  const plain = (address) => {
    const url = new URL(address, location.href);
    for (const name of [...url.searchParams.keys()]) if (PAGE.test(name)) url.searchParams.delete(name);
    return url.href;
  };
  const plainState = (state) => {
    if (!state?.alpine) return state;
    const kept = Object.entries(state.alpine).filter(([name]) => !PAGE.test(name));
    return { ...state, alpine: Object.fromEntries(kept.map(([name, value]) => [name, name === 'url' && typeof value === 'string' ? plain(value) : value])) };
  };
  // Put back together on the way back, a page writes its number in again.
  const tidy = () => {
    if (moving || !document.querySelector('.ssptmm-kept')) return;
    if (plain(location.href) !== location.href || Object.keys(history.state?.alpine ?? {}).some((name) => PAGE.test(name)))
      history.replaceState(plainState(history.state), '', plain(location.href));
  };

  let staying = 0;
  let presses = 0; // each brings one, and a second can be on its way before the first has
  const release = () => { clearTimeout(staying); staying = 0; presses = 0; delete history.pushState; };
  const stay = (name) => {
    clearTimeout(staying);
    presses++;
    history.pushState = (state, title, url) => {
      const to = new URL(url ?? location.href, location.href);
      // Back on page 1 the address has no number, and what is kept with it still does.
      const same = to.pathname === location.pathname && (to.searchParams.has(name) || state?.alpine?.[name] !== undefined);
      if (!same) return History.prototype.pushState.call(history, state, title, url);
      if (--presses <= 0) release();
      history.replaceState(plainState(state), title, plain(to.href));
    };
    staying = setTimeout(release, 20_000);
  };

  // The site's own button, without the jump to the top it makes.
  const press = (button) => {
    stay(/'([^']+)'/.exec(button.getAttribute('wire:click'))?.[1] ?? 'page');
    document.body.scrollIntoView = () => {};
    try { button.click(); } finally { delete document.body.scrollIntoView; }
  };

  const more = (clicked = false) => {
    for (const grid of gridsNow()) {
      const part = partOf(grid);
      const list = lists.get(numberOf(part));
      if (!list || list.waiting || list.back || (list.failed && !clicked)) continue;

      const area = (list.box ?? grid).getBoundingClientRect();
      if (!area.width || area.bottom - innerHeight > 1200) continue;

      const next = pager(part, 'nextPage(');
      if (!next) continue;
      if (list.box && list.box.children.length > MOST) { list.box.dataset.full = ''; continue; }

      if (!list.box) {
        list.box = document.createElement('div');
        list.box.className = grid.className + ' ssptmm-kept';
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'ssptmm-more';
        list.box.append(button);
        append(list, grid);
        const active = grid.contains(document.activeElement) ? document.activeElement : null;
        const key = active?.closest(CARDS)?.getAttribute('wire:key');
        grid.parentElement.append(list.box);
        if (key) {
          const copy = [...list.box.children].find((one) => one.dataset.key === key);
          [...copy.querySelectorAll('a, button')].find((one) => one.tagName === active.tagName
            && one.getAttribute('href') === active.getAttribute('href') && one.dataset.act === active.dataset.act)?.focus({ preventScroll: true });
        }
      }

      list.failed = false;
      list.waiting = setTimeout(() => { list.waiting = 0; list.failed = true; say(list, 'more'); }, 15_000);
      say(list, 'loading');
      press(next);
      return;
    }
  };

  // A filter, a search or another order while further down the list: from its first page, or the site
  // would show the fifth page of the new one.
  const rewind = (list, part) => {
    const first = list.box && pager(part, 'gotoPage(1,');
    if (!first) return false;
    clearTimeout(list.waiting);
    clearTimeout(list.timer);
    list.waiting = 0;
    list.back = true;
    list.timer = setTimeout(() => { list.back = false; list.failed = true; say(list, 'more'); }, 15_000);
    press(first);
    return true;
  };

  let picked = 0; // when a key last chose something in one of the site's boxes, which then clicks it itself
  document.addEventListener('keydown', (event) => {
    if (event.isTrusted && (event.key === 'Enter' || event.key === ' ') && event.target instanceof Element && event.target.closest('ui-select')) picked = performance.now();
  }, { capture: true, passive: true });

  const restart = (event) => {
    const target = event.target;
    if (!(target instanceof Element) || !(event.isTrusted || (performance.now() - picked < 400 && target.closest('ui-option')))) return;
    if (!(target instanceof Element) || target.closest('.ssptmm-kept, nav[role="navigation"]')) return;
    if (event.type === 'click' ? !target.closest('ui-option, [role="menuitem"], [wire\\:click]') : target.closest('ui-select')) return;
    const part = partOf(target);
    const list = lists.get(numberOf(part));
    if (!list?.box || list.back) return;
    if (list.waiting) list.restart = true;
    else rewind(list, part);
  };
  for (const kind of ['input', 'change', 'click']) document.addEventListener(kind, restart, { capture: true, passive: true });

  // ---------------------------------------------------------------- the place on a page

  // The site goes back to a page's top. It is put back where it was left.
  const spots = new Map(); // how far down each address was
  let focused = null;      // what the keyboard is on, in a list
  let spot = 0;
  let moving = false;
  let back = false;
  let quiet = 0;

  // A reload puts the page back where it was, which is a scroll too. A scrollbar's drag may say nothing
  // of itself, so some time after loading any scroll counts.
  let used = false;
  let input = -Infinity;
  for (const kind of ['wheel', 'keydown', 'pointerdown', 'touchmove'])
    document.addEventListener(kind, (event) => { if (event.isTrusted) { used = true; input = performance.now(); } }, { capture: true, passive: true });
  window.addEventListener('load', () => setTimeout(() => { used = true; }, 500));

  let after = 0;
  document.addEventListener('scroll', (event) => {
    if (event.target !== document || moving) return;
    spot = scrollY;
    // Going back, the address is the other page's already while this one is still shown.
    if (!back) spots.set(plain(location.href), spot);
    hideCard();
    const now = performance.now();
    if (!used) return;
    if (now > quiet) more();
    else if (now - input < 500) {
      // The end may be reached while it is quiet, and then nothing scrolls any more.
      clearTimeout(after);
      after = setTimeout(() => { if (!moving) more(); }, quiet - now + 10);
    }
  }, { passive: true });
  // At the very end there is nothing left to scroll, and on a tall window there may never be.
  document.addEventListener('wheel', (event) => { if (event.isTrusted && event.deltaY > 0) more(); }, { passive: true });

  document.addEventListener('alpine:navigate', (event) => { back = event.detail?.history === true; });
  document.addEventListener('alpine:navigating', () => {
    if (!back) spots.set(plain(location.href), scrollY);
    moving = true;
    release();
    hideCard();
    document.querySelectorAll('.ssptmm-view').forEach((one) => one.remove());
  });
  document.addEventListener('focusin', ({ target }) => { focused = target instanceof Element && target.closest('.ssptmm-kept') ? target : null; });
  document.addEventListener('pointerdown', () => { focused = null; }, { passive: true });
  document.addEventListener('alpine:navigated', () => {
    const to = back ? spots.get(plain(location.href)) ?? 0 : null;
    back = false;
    place();
    requestAnimationFrame(() => {
      moving = false;
      if (to) { quiet = performance.now() + 500; scrollTo({ top: to, behavior: 'instant' }); }
      spot = scrollY;
      tidy();
    });
  });

  // ---------------------------------------------------------------- the card beside a tile

  const wantedAbout = new Set();
  const askAbout = (id) => {
    if (!id || wantedAbout.has(id)) return;
    wantedAbout.add(id);
    send('about', [id]);
  };

  let over = null;
  let timer = 0;
  let card = null;
  const hideCard = () => { clearTimeout(timer); over = null; card?.remove(); };
  const tileId = (tile) => Number((tile.querySelector(':scope > .ssptmm-quick:not([data-state="hidden"])')?.dataset.item ?? '').split('/')[1]);

  const showCard = () => {
    const about = over && abouts.get(tileId(over));
    if (!about) return;
    card ??= Object.assign(document.createElement('div'), { className: 'ssptmm-about' });
    const part = (kind, texts) => {
      const one = document.createElement('div');
      one.className = kind;
      fill(one, texts, kind === 'tags' ? 'span' : 'div');
      return one;
    };
    const spt = part('spt', [about.spt]);
    spt.dataset.fits = about.fits;
    card.replaceChildren(part('name', [about.name]), part('teaser', [about.teaser]), part('dates', about.dates), spt, part('tags', about.tags));
    // Beside the page's body, not in it: the site keeps a copy of that to go back to.
    document.documentElement.append(card);
    const tile = over.getBoundingClientRect();
    const size = card.getBoundingClientRect();
    card.style.left = Math.max(4, tile.right + 8 + size.width < innerWidth ? tile.right + 8 : tile.left - 8 - size.width) + 'px';
    card.style.top = Math.max(4, Math.min(tile.top, innerHeight - size.height - 4)) + 'px';
  };

  document.addEventListener('mouseover', (event) => {
    const tile = event.target instanceof Element ? event.target.closest('.mod-list-component') : null;
    if (tile === over || !event.isTrusted) return;
    hideCard();
    if (!tile || menuOpen) return;
    over = tile;
    timer = setTimeout(() => { if (abouts.has(tileId(tile))) showCard(); else askAbout(tileId(tile)); }, 300);
  }, { passive: true });
  document.addEventListener('mouseout', (event) => { if (!event.relatedTarget) hideCard(); }, { passive: true });

  // ---------------------------------------------------------------- a description's picture, large

  const view = (picture) => {
    const all = [...document.querySelectorAll('.user-markdown img')].filter((one) => !one.closest('a') && one.getBoundingClientRect().width);
    let at = all.indexOf(picture);
    const dialog = document.createElement('dialog');
    dialog.className = 'ssptmm-view';
    const show = (step) => {
      at = (at + step + all.length) % all.length;
      const large = all[at].cloneNode();
      for (const name of ['class', 'style', 'width', 'height', 'sizes']) large.removeAttribute(name);
      dialog.replaceChildren(large);
    };
    dialog.addEventListener('click', () => dialog.close());
    dialog.addEventListener('close', () => dialog.remove());
    dialog.addEventListener('keydown', (event) => {
      if (event.key === 'ArrowLeft') show(-1);
      else if (event.key === 'ArrowRight') show(1);
    });
    show(0);
    document.documentElement.append(dialog);
    dialog.showModal();
  };

  const place = () => {
    restyle();
    tidy();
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

    // What a mod needs, and what needs it.
    for (const link of document.querySelectorAll('main li > a.group[href*="/mod/"]')) put(link.parentElement, null, itemOf(link), 'ssptmm-needs');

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
      hideOwned(data.hide);
      drawAll();
    } else if (data?.kind === 'hide') {
      hideOwned(data.hide);
    } else if (data?.kind === 'queue') {
      queue = data.items;
      drawAll();
    } else if (data?.kind === 'about') {
      abouts.set(data.id, data);
      if (over && tileId(over) === data.id) showCard();
      later();
    } else if (data?.kind === 'failed') {
      // The catalog could not be loaded: asked again in a minute, when SSPTMM tries it again.
      for (const id of data.ids) {
        asked.delete(data.of + '/' + id);
        if (states.get(data.of + '/' + id) === 'busy') states.set(data.of + '/' + id, 'none');
      }
      wantedAbout.delete(data.about);
      drawAll();
      setTimeout(later, 60_000);
    } else if (data?.kind === 'look') {
      sheet.replaceSync(data.css);
    } else if (data?.kind === 'menu') {
      menuOpen = true;
      hideCard();
    } else if (data?.kind === 'changed') {
      // Something was subscribed or removed. The buttons stay as they are until the answer comes.
      abouts.clear();
      wantedAbout.clear();
      later();
      const shown = new Set([...buttons()].map((button) => button.dataset.item));
      for (const name of [...states.keys()]) if (!shown.has(name)) states.delete(name);
      if (shown.size) ask([...shown]);
    }
  });

  // The site changes pages without loading a new one, and fills some in late.
  let waiting = 0;
  const later = () => { waiting ||= setTimeout(() => { waiting = 0; place(); }, 80); };
  new MutationObserver(() => { keep(); later(); }).observe(document, { childList: true, subtree: true });
  document.addEventListener('DOMContentLoaded', place);
})();
