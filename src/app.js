(function () {
  'use strict';

  const state = {
    data: null,
    busy: false,
    refreshing: false,
    launching: false,
    checkingUpdate: false,
    forcedUpdate: false
  };
  let cloudDirty = false;
  let lastI18nLang = '';
  let lastAccSig = '';
  let lastSelSig = '';
  let lastRefreshBtnHtml = '';
  let lastLaunchBtnHtml = '';
  const pending = new Map();
  let seq = 1;

  const $ = function (id) { return document.getElementById(id); };
  const statusPill = $('statusPill');
  const statusText = $('statusText');
  const localCountBadge = $('localCountBadge');
  const poolSummary = $('poolSummary');
  const poolCountBadge = $('poolCountBadge');
  const accountRows = $('accountRows');
  const accountEmpty = $('accountEmpty');
  const btnImport = $('btnImport');
  const selectedBox = $('selectedBox');
  const gamePath = $('gamePath');
  const btnBrowseGame = $('btnBrowseGame');
  const btnLaunch = $('btnLaunch');
  const launchHint = $('launchHint');
  const cloudSources = $('cloudSources');
  const btnSaveCloud = $('btnSaveCloud');
  const btnRefreshCloud = $('btnRefreshCloud');
  const btnCloudHelp = $('btnCloudHelp');
  const cloudStatus = $('cloudStatus');
  const cloudShareConsent = $('cloudShareConsent');
  const btnShareCloud = $('btnShareCloud');
  const liveStateBadge = $('liveStateBadge');
  const btnResetLive = $('btnResetLive');
  const btnUpdate = $('btnUpdate');
  const btnDisclaimer = $('btnDisclaimer');
  const btnLang = $('btnLang');
  const toastEl = $('toast');
  const modalHost = $('modalHost');
  const accountModSearch = $('accountModSearch');
  const accountModSearchClear = $('accountModSearchClear');
  const accountModSearchResults = $('accountModSearchResults');
  const accountListLabel = $('accountListLabel');

  let modsAll = null;
  let modsAllLoading = false;
  let modsAllLoaded = false;
  let modsAllError = '';
  let modsAllPromise = null;
  let modsAllReqSeq = 0;
  let modsByKey = {};
  let lastAccountsKeySig = '';
  let ownedModsCurrent = [];

  const THEMES = {
    zinc: { name: '\u77f3\u58a8\u6781\u7b80', en: 'Graphite', a: '#09090b', b: '#27272a', c: '#fafafa' },
    mist: { name: '\u96fe\u767d\u6781\u7b80', en: 'Mist', a: '#101318', b: '#27313f', c: '#cbd5e1' },
    emerald: { name: '\u6df1\u6d77\u58a8\u7eff', en: 'Emerald', a: '#07120e', b: '#10261e', c: '#34d399' },
    linear: { name: 'Linear', en: 'Linear', a: '#08090a', b: '#23252a', c: '#5e6ad2' },
    macos: { name: 'macOS', en: 'macOS', a: '#f5f5f7', b: '#e3e3e8', c: '#007aff' },
    nord: { name: 'Nord', en: 'Nord', a: '#2e3440', b: '#434c5e', c: '#88c0d0' }
  };
  const ACCENTS = {
    'default': { zh: '\u4e3b\u9898\u9ed8\u8ba4', en: 'Theme default' },
    '#3b82f6': { zh: '\u5929\u84dd', en: 'Sky blue' },
    '#22c55e': { zh: '\u7eff\u8272', en: 'Green' },
    '#f59e0b': { zh: '\u7425\u73c0', en: 'Amber' },
    '#8b5cf6': { zh: '\u7d2b\u7f57\u5170', en: 'Violet' },
    '#ec4899': { zh: '\u7c89\u8272', en: 'Pink' }
  };
  const ui = { theme: 'zinc', mode: 'light', accent: 'default', lang: 'zh' };

  function L(zh, en) {
    return ui.lang === 'en' ? en : zh;
  }

  function applyI18n() {
    const lang = ui.lang === 'en' ? 'en' : 'zh-CN';
    if (lastI18nLang === lang) return;
    lastI18nLang = lang;
    document.documentElement.setAttribute('lang', lang);
    const attrMap = [['data-en', null], ['data-en-title', 'title'], ['data-en-placeholder', 'placeholder'], ['data-en-aria', 'aria-label']];
    attrMap.forEach(function (pair) {
      document.querySelectorAll('[' + pair[0] + ']').forEach(function (el) {
        if (pair[1] === null) {
          if (el.dataset.zh === undefined) el.dataset.zh = el.textContent;
          el.textContent = ui.lang === 'en' ? el.getAttribute('data-en') : el.dataset.zh;
        } else {
          if (el.getAttribute('data-zh-' + pair[1]) === null) el.setAttribute('data-zh-' + pair[1], el.getAttribute(pair[1]) || '');
          el.setAttribute(pair[1], ui.lang === 'en' ? el.getAttribute(pair[0]) : el.getAttribute('data-zh-' + pair[1]));
        }
      });
    });
    if (btnLang) btnLang.title = L('\u5207\u6362\u754c\u9762\u8bed\u8a00', 'Switch language');
  }

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
    });
  }

  function refreshIcons() {
    try { if (window.lucide && typeof window.lucide.createIcons === 'function') window.lucide.createIcons(); } catch (e) { }
  }

  function api(action, payload) {
    return new Promise(function (resolve, reject) {
      if (!window.chrome || !window.chrome.webview) {
        reject(new Error(L('\u8bf7\u901a\u8fc7\u72ec\u7acb\u7248\u7a0b\u5e8f\u6253\u5f00\u754c\u9762', 'Please open this interface from the Ashby desktop app')));
        return;
      }
      const id = seq++;
      pending.set(id, { resolve: resolve, reject: reject });
      window.chrome.webview.postMessage({ id: id, action: action, payload: payload || {} });
    });
  }

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', function (ev) {
      let m = ev.data;
      if (typeof m === 'string') {
        try { m = JSON.parse(m); } catch (e) { return; }
      }
      if (!m) return;
      if (m.event === 'window.state') { updateWindowState(!!m.maximized); return; }
      if (!m.id) return;
      const p = pending.get(m.id);
      if (!p) return;
      pending.delete(m.id);
      if (m.ok) p.resolve(m.data);
      else p.reject(new Error(m.error || L('\u64cd\u4f5c\u5931\u8d25', 'Operation failed')));
    });
  }

  let toastTimer = null;
  function showToast(msg) {
    if (!toastEl) return;
    toastEl.textContent = msg || '';
    toastEl.classList.add('show');
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { toastEl.classList.remove('show'); }, 2400);
  }

  function contrastFg(hex) {
    let h = String(hex || '').replace('#', '');
    if (h.length === 3) h = h[0] + h[0] + h[1] + h[1] + h[2] + h[2];
    const r = parseInt(h.slice(0, 2), 16) || 0;
    const g = parseInt(h.slice(2, 4), 16) || 0;
    const b = parseInt(h.slice(4, 6), 16) || 0;
    return (r * 299 + g * 587 + b * 114) / 1000 > 142 ? '#09090b' : '#fafafa';
  }
  function applyTheme() {
    const light = ui.mode === 'light';
    document.body.setAttribute('data-theme', ui.theme);
    document.body.classList.toggle('light', light);
    if (ui.accent === 'default') {
      document.body.style.removeProperty('--primary');
      document.body.style.removeProperty('--primary-fg');
    } else {
      document.body.style.setProperty('--primary', ui.accent);
      document.body.style.setProperty('--primary-fg', contrastFg(ui.accent));
    }
    const t = THEMES[ui.theme] || THEMES.zinc;
    const dot = $('themePillDot');
    if (dot) { dot.style.setProperty('--pv-a', t.a); dot.style.setProperty('--pv-b', t.b); dot.style.setProperty('--pv-c', t.c); }
    const label = $('themePillLabel');
    if (label) label.textContent = L(t.name, t.en) + ' \u00b7 ' + (light ? L('\u6d45\u8272', 'Light') : L('\u6df1\u8272', 'Dark'));
    const al = $('accentLabel');
    const acc = ACCENTS[ui.accent] || ACCENTS['default'];
    if (al) al.textContent = '\u00b7 ' + L(acc.zh, acc.en);
    document.querySelectorAll('[data-theme-set]').forEach(function (b) { b.classList.toggle('active', b.getAttribute('data-theme-set') === ui.theme); });
    document.querySelectorAll('[data-mode-set]').forEach(function (b) { b.classList.toggle('active', b.getAttribute('data-mode-set') === ui.mode); });
    document.querySelectorAll('.swatch').forEach(function (b) {
      const val = b.getAttribute('data-accent-color') || 'default';
      b.classList.toggle('active', val === ui.accent);
    });
    try { localStorage.setItem('ashby_ui_v2', JSON.stringify(ui)); } catch (e) { }
    if (window.chrome && window.chrome.webview) {
      try {
        const bg = getComputedStyle(document.body).getPropertyValue('--bg').trim();
        if (bg) api('window.theme', { bg: bg }).catch(function () { });
      } catch (e) { }
    }
  }
  try {
    const saved = JSON.parse(localStorage.getItem('ashby_ui_v2') || 'null');
    if (saved && saved.theme && THEMES[saved.theme]) ui.theme = saved.theme;
    if (saved && (saved.mode === 'light' || saved.mode === 'dark')) ui.mode = saved.mode;
    if (saved && (saved.accent === 'default' || /^#[0-9a-fA-F]{6}$/.test(saved.accent || ''))) ui.accent = saved.accent;
    if (saved && (saved.lang === 'zh' || saved.lang === 'en')) ui.lang = saved.lang;
  } catch (e) { }

  const themePop = $('themePop');
  const themeBtn = $('themeMenuBtn');
  if (themeBtn) themeBtn.addEventListener('click', function (e) { e.stopPropagation(); themePop.classList.toggle('open'); });
  document.addEventListener('click', function (e) {
    if (themePop && themePop.classList.contains('open') && !themePop.contains(e.target) && !themeBtn.contains(e.target)) themePop.classList.remove('open');
  });
  document.querySelectorAll('[data-theme-set]').forEach(function (b) {
    b.addEventListener('click', function () { ui.theme = b.getAttribute('data-theme-set'); applyTheme(); });
  });
  document.querySelectorAll('[data-mode-set]').forEach(function (b) {
    b.addEventListener('click', function () { ui.mode = b.getAttribute('data-mode-set'); applyTheme(); });
  });
  document.querySelectorAll('.swatch').forEach(function (b) {
    b.addEventListener('click', function () { ui.accent = b.getAttribute('data-accent-color') || 'default'; applyTheme(); });
  });
  const themeToggle = $('themeToggle');
  if (themeToggle) themeToggle.addEventListener('click', function () {
    ui.mode = ui.mode === 'light' ? 'dark' : 'light';
    applyTheme();
  });
  if (btnLang) btnLang.addEventListener('click', function () {
    ui.lang = ui.lang === 'en' ? 'zh' : 'en';
    applyTheme();
    applyI18n();
    api('lang.set', { lang: ui.lang }).catch(function () { });
    if (state.data) render(state.data);
  });

  const DISCLAIMER_COUNTDOWN_SECONDS = 25;
  const disclaimerState = { mode: '', countdownLeft: 0, timer: null, agreed: false, agreedTried: false, agreeBtn: null, countdownEl: null, checkEl: null };
  function stopDisclaimerTimer() {
    if (disclaimerState.timer) { clearInterval(disclaimerState.timer); disclaimerState.timer = null; }
  }
  function closeModal(force) {
    if (!modalHost) return;
    if (disclaimerState.mode === 'first' && force !== true) return;
    if (state.forcedUpdate && force !== true) return;
    if (!state.forcedUpdate) stopDisclaimerTimer();
    else modalHost.innerHTML = '';
    if (!state.forcedUpdate) disclaimerState.mode = '';
    state.forcedUpdate = false;
    disclaimerState.agreed = false;
    disclaimerState.agreedTried = false;
    modalHost.innerHTML = '';
  }
  function openModal(opts) {
    const buttons = opts.buttons || [];
    let buttonsHtml = '';
    buttons.forEach(function (b, i) {
      const ico = b.icon ? '<i data-lucide="' + esc(b.icon) + '"></i>' : '';
      const idAttr = b.id ? ' id="' + esc(b.id) + '"' : '';
      const disAttr = b.disabled ? ' disabled' : '';
      buttonsHtml += '<button' + idAttr + ' class="' + esc(b.cls || 'btn btn-outline btn-sm') + '" data-modal-btn="' + i + '"' + disAttr + '>' + ico + esc(b.label || '') + '</button>';
    });
    const panelClass = opts.panelClass ? ' ' + esc(opts.panelClass) : '';
    const closeX = opts.showClose === false ? '' : '<button class="icon-btn modal-close" data-close-modal aria-label="' + esc(L('\u5173\u95ed', 'Close')) + '"><i data-lucide="x"></i></button>';
    state.forcedUpdate = !!opts.forced;
    modalHost.innerHTML =
      '<div class="modal open" role="dialog" aria-modal="true">' +
        '<div class="modal-panel' + panelClass + '">' +
          '<div class="modal-head">' +
            '<div class="modal-app-ico"><i data-lucide="' + esc(opts.icon || 'info') + '"></i></div>' +
            '<div class="modal-title">' + esc(opts.title || '') + '</div>' +
            (opts.titleBadgeHtml || '') +
            closeX +
          '</div>' +
          '<div class="modal-body">' + (opts.bodyHtml || '') + '</div>' +
          '<div class="modal-foot">' + buttonsHtml + '</div>' +
        '</div>' +
      '</div>';
    const root = modalHost.querySelector('.modal');
    if (root) {
      root.addEventListener('click', function (e) { if (e.target === root && opts.dismissible !== false && !opts.forced) closeModal(); });
    }
    modalHost.querySelectorAll('[data-close-modal]').forEach(function (el) { el.addEventListener('click', function () { closeModal(); }); });
    modalHost.querySelectorAll('[data-modal-btn]').forEach(function (el) {
      el.addEventListener('click', function () {
        if (el.disabled) return;
        const idx = parseInt(el.getAttribute('data-modal-btn'), 10);
        const b = buttons[idx];
        if (b && typeof b.onclick === 'function') b.onclick();
      });
    });
    refreshIcons();
  }
  document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape') {
      if (disclaimerState.mode === 'first' || state.forcedUpdate) return;
      closeModal(); if (themePop) themePop.classList.remove('open');
    }
  });

  function remainingText(a) {
    if (!a) return '';
    if (a.expired) return L('\u5df2\u8fc7\u671f', 'Expired');
    const d = Number(a.remainingDays || 0);
    if (d >= 1) return L('\u5269\u4f59 ' + d + ' \u5929', d + (d === 1 ? ' day left' : ' days left'));
    return L('\u4e0d\u8db3 1 \u5929', 'Less than 1 day');
  }

  function sourceLabel(a) {
    if (!a) return '';
    return a.source === 'local' ? L('\u672c\u5730\u5bfc\u5165', 'Local import') : L('\u4e91\u7aef', 'Cloud');
  }

  function accountName(name) {
    const s = String(name || '');
    if (ui.lang !== 'en') return s;
    const m = s.match(/^\u8d26\u53f7(.*)$/);
    return m ? 'Account ' + m[1] : s;
  }

  function canonicalAccountName(name) {
    const s = String(name || '');
    if (ui.lang !== 'en') return s;
    const m = s.match(/^Account (\d+)$/);
    return m ? '\u8d26\u53f7' + m[1] : s;
  }

  function accountByKey(key) {
    const accounts = (state.data && state.data.accounts) || [];
    for (let i = 0; i < accounts.length; i++) if (accounts[i].key === key) return accounts[i];
    return null;
  }

  function modsAllEntry(key) {
    if (modsByKey[key]) return modsByKey[key];
    if (modsAll && modsAll.accounts) {
      for (let i = 0; i < modsAll.accounts.length; i++) if (modsAll.accounts[i].key === key) return modsAll.accounts[i];
    }
    return null;
  }

  function modCountState(a) {
    const entry = modsAllEntry(a.key);
    if (entry) {
      if (entry.error && (!entry.mods || !entry.mods.length)) return { error: true, msg: entry.error };
      return { count: (entry.mods || []).length };
    }
    if (modsAllLoading) return { loading: true };
    if (modsAllError) return { error: true, msg: modsAllError };
    return { loading: true };
  }

  function modCountBadgeHtml(a) {
    const stt = modCountState(a);
    if (stt.loading) return '<span class="badge badge-blue" title="' + esc(L('\u6b63\u5728\u67e5\u8be2\u4ed8\u8d39 MOD \u6570\u91cf', 'Loading paid MOD count')) + '">' + L('\u4ed8\u8d39 MOD \u2026', 'Paid MOD \u2026') + '</span>';
    if (stt.error) return '<span class="badge badge-amber" title="' + esc(stt.msg || '') + '">' + L('\u4ed8\u8d39 MOD ?', 'Paid MOD ?') + '</span>';
    return '<span class="badge badge-blue">' + L('\u4ed8\u8d39 MOD ' + stt.count, stt.count + ' paid MODs') + '</span>';
  }

  function thumbSrc(u) {
    const raw = String(u || '').trim();
    if (!raw) return '';
    try {
      const x = new URL(raw);
      if (/(^|\.)forgecdn\.net$/i.test(x.hostname)) return 'https://wsrv.nl/?url=' + encodeURIComponent(x.href) + '&w=96&h=96&fit=cover&output=webp&q=72';
    } catch (e) { }
    return raw;
  }

  function modLogoHtml(m) {
    return m.logo
      ? '<img src="' + esc(thumbSrc(m.logo)) + '" data-fallback="' + esc(m.logo) + '" onerror="if(this.dataset.fallback){this.onerror=null;this.src=this.dataset.fallback}" alt="" loading="lazy" decoding="async" style="width:38px;height:38px;border-radius:10px;object-fit:cover;flex:none;background:var(--bg-muted,var(--card));">'
      : '<div class="mod-ico" style="width:38px;height:38px;border-radius:10px;flex:none;">' + esc(String((m.name || 'M').slice(0, 1))) + '</div>';
  }

  function loadAllMods() {
    const mySeq = ++modsAllReqSeq;
    modsAllLoading = true;
    modsAllError = '';
    const p = api('mods.all').then(function (res) {
      if (mySeq !== modsAllReqSeq) return null;
      modsAll = res && res.accounts ? res : { accounts: [] };
      modsAllLoaded = true;
      modsAllLoading = false;
      modsAllPromise = null;
      if (state.data) render(state.data);
      renderAllModsSearch();
      return modsAll;
    }).catch(function (e) {
      if (mySeq !== modsAllReqSeq) return null;
      modsAllLoading = false;
      modsAllPromise = null;
      modsAllError = (e && e.message) || L('\u67e5\u8be2\u5931\u8d25', 'Query failed');
      if (state.data) render(state.data);
      renderAllModsSearch();
      return null;
    });
    modsAllPromise = p;
    return p;
  }

  function allModGroups() {
    const groups = [];
    const map = {};
    const accounts = (modsAll && modsAll.accounts) || [];
    accounts.forEach(function (acc) {
      const entry = modsByKey[acc.key] || acc;
      const mods = entry.mods || [];
      mods.forEach(function (m) {
        const idKey = String(m.id);
        let g = map[idKey];
        if (!g) {
          g = { id: m.id, name: m.name || ('MOD ' + m.id), logo: m.logo || '', accounts: [], dup: m.duplicateCount || 0 };
          map[idKey] = g;
          groups.push(g);
        }
        if (g.accounts.indexOf(acc.key) < 0) g.accounts.push(acc.key);
      });
    });
    return groups;
  }

  function renderAllModsSearch() {
    if (!accountModSearch || !accountModSearchResults) return;
    const q = String(accountModSearch.value || '').trim().toLowerCase();
    if (accountModSearchClear) accountModSearchClear.hidden = !q;
    if (!q) {
      accountModSearchResults.hidden = true;
      accountModSearchResults.innerHTML = '';
      if (accountRows) accountRows.hidden = false;
      if (accountListLabel) accountListLabel.hidden = false;
      if (accountEmpty) accountEmpty.hidden = !!(state.data && (state.data.accounts || []).length);
      return;
    }
    if (accountRows) accountRows.hidden = true;
    if (accountListLabel) accountListLabel.hidden = true;
    if (accountEmpty) accountEmpty.hidden = true;
    accountModSearchResults.hidden = false;
    if (modsAllLoading && !modsAll) {
      accountModSearchResults.innerHTML = '<div class="search-summary">' + L('\u6b63\u5728\u67e5\u8be2\u6240\u6709\u8d26\u53f7\u7684\u5df2\u8d2d MOD\u2026', 'Loading paid MODs for all accounts...') + '</div>';
      return;
    }
    if (modsAllError && !modsAll) {
      accountModSearchResults.innerHTML = '<div class="search-summary">' + L('\u67e5\u8be2\u5df2\u8d2d MOD \u5931\u8d25\uff1a', 'Failed to load paid MODs: ') + esc(modsAllError) + '</div>';
      return;
    }
    const all = allModGroups();
    const matched = [];
    for (let i = 0; i < all.length; i++) {
      const g = all[i];
      if (String(g.name || '').toLowerCase().indexOf(q) >= 0 || String(g.id).toLowerCase().indexOf(q) >= 0) matched.push(g);
    }
    const shown = matched.slice(0, 200);
    const accountTotal = ((modsAll && modsAll.accounts) || []).length;
    let html = '<div class="search-summary">' + L('\u627e\u5230 <b>' + matched.length + '</b> \u4e2a\u5339\u914d\u7684\u5df2\u8d2d MOD\uff08\u5171 ' + accountTotal + ' \u4e2a\u8d26\u53f7\uff09', 'Found <b>' + matched.length + '</b> matching paid MODs across ' + accountTotal + ' accounts') + '</div>';
    if (!matched.length) {
      html += '<div class="account-empty" style="border:1px dashed var(--border);border-radius:10px;padding:14px;text-align:center;color:var(--muted-fg);font-size:11.5px">' + L('\u6ca1\u6709\u627e\u5230\u5339\u914d\u7684\u5df2\u8d2d MOD\u3002', 'No matching paid MODs.') + '</div>';
    } else {
      html += '<div class="search-results">';
      shown.forEach(function (g) {
        const accBadges = g.accounts.map(function (k) {
          const a = accountByKey(k);
          const nm = a ? accountName(a.name) : L('\u672a\u77e5\u8d26\u53f7', 'Unknown account');
          return '<span class="badge badge-blue" title="' + esc(nm) + '">' + esc(nm) + '</span>';
        }).join('');
        const dup = g.dup > 0 ? ' <span class="badge badge-amber" title="' + esc(L('\u4e0e ' + g.dup + ' \u4e2a\u5176\u4ed6\u8d26\u53f7\u91cd\u590d', 'Duplicate on ' + g.dup + ' other account' + (g.dup === 1 ? '' : 's'))) + '">' + esc(L('\u91cd\u590d', 'Duplicate')) + '</span>' : '';
        html += '<div class="mod-row">' + modLogoHtml(g) +
          '<div class="mod-meta-block"><div class="mod-name">' + esc(g.name) + dup + '</div><div class="mod-meta">ID ' + esc(g.id) + '</div></div>' +
          '<div class="search-acc-badges">' + accBadges + '</div></div>';
      });
      html += '</div>';
      if (matched.length > shown.length) html += '<div class="search-summary" style="margin-top:8px">' + L('\u4ec5\u663e\u793a\u524d 200 \u4e2a\u7ed3\u679c\uff0c\u8bf7\u8f93\u5165\u66f4\u7cbe\u786e\u7684\u5173\u952e\u8bcd\u3002', 'Showing the first 200 results. Type a more specific keyword.') + '</div>';
    }
    accountModSearchResults.innerHTML = html;
  }

  function localizeHostMessage(msg) {
    let s = String(msg || '');
    if (ui.lang !== 'en' || !s) return s;
    const dupName = s.match(/^\u5df2\u5b58\u5728\u540c\u540d\u8d26\u53f7\u300c(.+)\u300d$/);
    if (dupName) return 'An account named "' + accountName(dupName[1]) + '" already exists';
    const rules = [
      [/^\u6e38\u620f\u6b63\u5728\u8fd0\u884c\u4e2d\uff0c\u8bf7\u5148\u9000\u51fa\u6e38\u620f/, 'The game is running. Please exit the game first.'],
      [/^\u6e38\u620f\u6b63\u5728\u8fd0\u884c\u4e2d\uff0c\u8bf7\u5148\u9000\u51fa\u6e38\u620f\u540e\u518d\u542f\u52a8/, 'The game is running. Please exit the game before launching again.'],
      [/^\u6e38\u620f\u6b63\u5728\u8fd0\u884c\u4e2d$/, 'The game is running'],
      [/^\u672a\u627e\u5230\u6e38\u620f\u76ee\u5f55\uff0c\u8bf7\u5148\u70b9\u51fb\u300c\u66f4\u6539\u300d\u9009\u62e9\u6e38\u620f\u6839\u76ee\u5f55/, 'Game folder not found. Click Change to select the game root folder first.'],
      [/^\u672a\u627e\u5230\u6e38\u620f\u76ee\u5f55\uff0c\u65e0\u6cd5\u5b9a\u4f4d\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6/, 'Game folder not found; cannot locate the local login session file.'],
      [/^\u8bf7\u5148\u5728\u8d26\u53f7\u5217\u8868\u4e2d\u9009\u62e9\u4e00\u4e2a\u8d26\u53f7/, 'Please select an account from the list first.'],
      [/^\u8bf7\u5148\u9009\u62e9\u8d26\u53f7/, 'Please select an account first.'],
      [/^\u6240\u9009\u7684\u8d26\u53f7\u5df2\u8fc7\u671f/, 'The selected account has expired.'],
      [/^\u6240\u9009\u8d26\u53f7\u7684\u51ed\u636e\u5df2\u8fc7\u671f\uff0c\u8bf7\u91cd\u65b0\u5bfc\u5165\/\u5237\u65b0\u4e91\u7aef\uff0c\u6216\u6539\u9009\u5176\u4ed6\u8d26\u53f7/, 'The selected account credential has expired. Import/refresh cloud data or choose another account.'],
      [/^\u6240\u9009\u8d26\u53f7\u7684\u51ed\u636e\u5df2\u8fc7\u671f\uff0c\u8bf7\u91cd\u65b0\u5bfc\u5165\u6216\u5237\u65b0\u4e91\u7aef\u8d26\u53f7/, 'The selected account credential has expired. Re-import it or refresh cloud accounts.'],
      [/^\u627e\u4e0d\u5230\u6240\u9009\u8d26\u53f7\uff0c\u8bf7\u5237\u65b0\u540e\u91cd\u8bd5/, 'Selected account not found. Refresh and try again.'],
      [/^\u627e\u4e0d\u5230\u8981\u5220\u9664\u7684\u672c\u5730\u5bfc\u5165\u8d26\u53f7/, 'Local imported account to delete was not found.'],
      [/^\u672a\u9009\u62e9\u8d26\u53f7\uff0c\u8bf7\u5148\u5728\u8d26\u53f7\u5217\u8868\u4e2d\u9009\u62e9\u4e00\u4e2a\u8d26\u53f7/, 'No account selected. Select an account from the list first.'],
      [/^\u542f\u52a8\u672c\u673a\u8ba4\u8bc1\u8f6c\u53d1\u5931\u8d25\uff1a/, 'Failed to start local auth forwarding: '],
      [/^\u6ce8\u5165\u5931\u8d25\uff1a/, 'Injection failed: '],
      [/^\u542f\u52a8\u6e38\u620f\u5931\u8d25\uff1a/, 'Failed to launch game: '],
      [/^\u8bf7\u5148\u901a\u8fc7\u72ec\u7acb\u7248\u7a0b\u5e8f\u6253\u5f00/, 'Please open this interface from the Ashby desktop app.'],
      [/^\u5f53\u524d\u5df2\u662f\u6700\u65b0\u7248\u672c/, 'You are using the latest version.'],
      [/^\u53d1\u73b0\u65b0\u7248\u672c\uff0c\u8bf7\u7acb\u5373\u66f4\u65b0/, 'A new version is available. Please update now.'],
      [/^GitHub \u4ed3\u5e93\u6682\u672a\u53d1\u5e03\u53ef\u7528\u7248\u672c/, 'No published release is available in the GitHub repository yet.'],
      [/^\u68c0\u67e5\u66f4\u65b0\u5931\u8d25\uff1a/, 'Update check failed: '],
      [/^\u6ca1\u6709\u53ef\u7528\u7684\u66f4\u65b0\u4e0b\u8f7d\u5730\u5740/, 'No update download URL is available.'],
      [/^\u66f4\u65b0\u4e0b\u8f7d\u5730\u5740\u65e0\u6548/, 'Invalid update download URL.'],
      [/^\u66f4\u65b0\u6587\u4ef6\u4e0b\u8f7d\u5931\u8d25\uff1a/, 'Update download failed: '],
      [/^\u66f4\u65b0\u6587\u4ef6\u5927\u5c0f\u5f02\u5e38/, 'Unexpected update file size.'],
      [/^\u54cd\u5e94\u5185\u5bb9\u8d85\u8fc7\u5927\u5c0f\u9650\u5236/, 'Response exceeded the size limit.'],
      [/^\u672a\u627e\u5230\u66f4\u65b0\u6587\u4ef6/, 'Update file not found.'],
      [/^\u5f53\u524d\u4f1a\u8bdd\u8ba4\u8bc1\u8f6c\u53d1\u6b63\u5728\u8fd0\u884c/, 'Local auth forwarding is currently running.'],
      [/^\u672a\u77e5\u64cd\u4f5c\uff1a/, 'Unknown action: '],
      [/^\u64cd\u4f5c\u5931\u8d25$/, 'Operation failed'],
      [/^\u9009\u62e9\u8d26\u53f7\u5931\u8d25/, 'Failed to select account'],
      [/^\u4fdd\u5b58\u5931\u8d25/, 'Save failed'],
      [/^\u5220\u9664\u5931\u8d25/, 'Delete failed'],
      [/^\u542f\u52a8\u5931\u8d25/, 'Launch failed'],
      [/^\u9009\u62e9\u6e38\u620f\u76ee\u5f55\u5931\u8d25/, 'Failed to select game folder'],
      [/^\u9009\u62e9\u6587\u4ef6\u5931\u8d25/, 'Failed to select file'],
      [/^\u5bfc\u5165\u5931\u8d25/, 'Import failed'],
      [/^\u68c0\u67e5\u66f4\u65b0\u5931\u8d25/, 'Update check failed'],
      [/^\u4e91\u7aef\u5237\u65b0\u5931\u8d25/, 'Cloud refresh failed'],
      [/^\u5176\u4ed6|^\u6ca1\u6709\u627e\u5230\u767b\u5f55\u51ed\u636e\uff08\u8fd9\u4e0d\u662f\u6709\u6548\u7684\u8d26\u53f7\u6587\u4ef6\uff09$/, 'Login credential not found (not a valid account file)'],
      [/^\u6ca1\u6709\u53ef\u5bfc\u5165\u7684\u6709\u6548\u8d26\u53f7\uff08\u51ed\u636e\u53ef\u80fd\u5df2\u8fc7\u671f\uff09$/, 'No valid account can be imported (credentials may have expired)'],
      [/^\u6ca1\u6709\u5f85\u5bfc\u5165\u7684\u8d26\u53f7\uff0c\u8bf7\u91cd\u65b0\u9009\u62e9 JSON \u6587\u4ef6$/, 'No pending account to import. Select the JSON file again.'],
      [/^\u4e0d\u662f\u6709\u6548\u7684\u8d26\u53f7\u767b\u5f55\u51ed\u636e$/, 'Not a valid account login credential'],
      [/^\u51ed\u636e\u5df2\u8fc7\u671f\uff08(.+)\uff09$/, 'Credential expired ($1)'],
      [/^\u6587\u4ef6\u4e0d\u5b58\u5728$/, 'File not found'],
      [/^\u6587\u4ef6\u8d85\u8fc7 256 KB \u9650\u5236$/, 'File exceeds the 256 KB limit'],
      [/^\u6839\u8282\u70b9\u5fc5\u987b\u662f JSON \u5bf9\u8c61$/, 'Root node must be a JSON object'],
      [/^authToken \u4e3a\u7a7a\uff08\u8d26\u53f7\u53ef\u80fd\u5c1a\u672a\u767b\u5f55\u6216\u5df2\u9000\u51fa\uff09$/, 'authToken is empty (the account may not be logged in)'],
      [/^\u683c\u5f0f\u65e0\u6548$/, 'Invalid format'],
      [/^\u4e0d\u662f\u6709\u6548\u7684\u8d26\u53f7\u6587\u4ef6$/, 'Not a valid account file'],
      [/^\u8d26\u53f7\u540d\u79f0\u4e0d\u80fd\u4e3a\u7a7a$/, 'Account name cannot be empty'],
      [/^\u5df2\u5b58\u5728\u540c\u540d\u8d26\u53f7\u300c(.+)\u300d$/, 'An account named "$1" already exists'],
      [/^\u6ca1\u6709\u53ef\u7528\u7684\u4e91\u7aef\u6e05\u5355\u6765\u6e90$/, 'No usable cloud list source'],
      [/^\u6ca1\u6709\u53ef\u7528\u7684\u4e91\u7aef\u6e05\u5355\u5730\u5740$/, 'No usable cloud list address'],
      [/^\u6e38\u620f\u76ee\u5f55/, 'Game folder'],
      [/^\u6240\u9009\u76ee\u5f55\u4e0b\u672a\u627e\u5230\u6e38\u620f\u7a0b\u5e8f\uff0c\u8bf7\u9009\u62e9 ARK Survival Ascended \u6839\u76ee\u5f55$/, 'Game executable not found in the selected folder. Select the ARK Survival Ascended root folder.'],
      [/^\u8d26\u53f7 /, 'Account '],
      [/^\u627e\u4e0d\u5230\u8981\u5206\u4eab\u7684\u8d26\u53f7/, 'Account to share was not found'],
      [/^\u627e\u4e0d\u5230\u8be5\u8d26\u53f7\u7684\u53ef\u7528\u51ed\u636e/, 'No usable credential found for this account'],
      [/^\u8be5\u8d26\u53f7\u5df2\u8fc7\u671f\uff0c\u65e0\u6cd5\u5206\u4eab/, 'This account has expired and cannot be shared'],
      [/^\u5206\u4eab\u5185\u5bb9\u52a0\u5bc6\u5931\u8d25/, 'Failed to encrypt the share payload'],
      [/^\u5206\u4eab\u5185\u5bb9\u751f\u6210\u5931\u8d25/, 'Failed to prepare the share payload'],
      [/^\u5206\u4eab\u670d\u52a1\u8fd4\u56de\u5931\u8d25/, 'The sharing service returned an error'],
      [/^\u53d1\u9001\u5931\u8d25\uff08HTTP (\d+)\uff09/, 'Send failed (HTTP $1)'],
      [/^\u53d1\u9001\u5931\u8d25\uff0c\u8bf7\u68c0\u67e5\u7f51\u7edc/, 'Send failed. Check the network connection']
    ];
    for (let i = 0; i < rules.length; i++) {
      if (rules[i][0].test(s)) { s = s.replace(rules[i][0], rules[i][1]); break; }
    }
    return s;
  }

  function localizeCloudMessage(msg) {
    const s = String(msg || '');
    if (ui.lang !== 'en' || !s) return s;
    let m = s.match(/^\u4e91\u7aef\u5df2\u5237\u65b0\uff1a(\d+) \u4e2a\u8d26\u53f7(?:\uff0c(\d+) \u4e2a\u6765\u6e90\u5931\u8d25)?/);
    if (m) return 'Cloud refreshed: ' + m[1] + ' account' + (m[1] === '1' ? '' : 's') + (m[2] ? ', ' + m[2] + ' source' + (m[2] === '1' ? '' : 's') + ' failed' : '');
    if (s.indexOf('\u4e91\u7aef\u5237\u65b0\u5931\u8d25\uff0c\u5df2\u4f7f\u7528\u7f13\u5b58\uff1a') === 0) return 'Cloud refresh failed, using cached data: ' + localizeHostMessage(s.substring('\u4e91\u7aef\u5237\u65b0\u5931\u8d25\uff0c\u5df2\u4f7f\u7528\u7f13\u5b58\uff1a'.length));
    if (s.indexOf('\u4e91\u7aef\u6e05\u5355\u5730\u5740\u5df2\u4fdd\u5b58') === 0) return 'Cloud list addresses saved. Click Refresh Cloud to apply.';
    if (s.indexOf('\u5df2\u5207\u6362\u4e3a\u5185\u7f6e\u516c\u5f00\u4e91\u7aef\u6e05\u5355') === 0) return 'Using the built-in public cloud list.';
    if (s.indexOf('\u5df2\u6e05\u7a7a\u4e91\u7aef\u6e05\u5355\u5730\u5740') === 0) return 'Cloud list addresses cleared.';
    if (s.indexOf('\u672a\u914d\u7f6e\u4e91\u7aef\u6e05\u5355\u5730\u5740') === 0) return 'No cloud list address configured.';
    if (s.indexOf('\u5df2\u5bfc\u5165 ') === 0) return localizeHostMessage(s);
    return localizeHostMessage(s);
  }

  function getSelected(d) {
    if (!d || !d.accounts) return null;
    for (let i = 0; i < d.accounts.length; i++) {
      const a = d.accounts[i];
      if (a.selected || (d.selectedKey && a.key === d.selectedKey)) return a;
    }
    return null;
  }

  function canLaunch() {
    const d = state.data;
    if (!d || state.busy || state.launching || d.gameRunning || d.sessionActive || !d.gameExists) return false;
    if (!d.selectedKey || !d.selectedUsable) return false;
    return !!getSelected(d);
  }

  function selectedMarkHtml() {
    return '<span class="selected-mark"><i data-lucide="check"></i>' + L('\u5df2\u9009', 'Selected') + '</span>';
  }

  function updateBusy() {
    const d = state.data || {};
    btnImport.disabled = state.busy;
    btnSaveCloud.disabled = state.busy;
    btnBrowseGame.disabled = state.busy;
    btnRefreshCloud.disabled = state.busy;
    const refreshHtml = state.refreshing ? '<i data-lucide="loader"></i>' + L('\u5237\u65b0\u4e2d\u2026', 'Refreshing\u2026') : '<i data-lucide="refresh-cw"></i>' + L('\u5237\u65b0\u4e91\u7aef', 'Refresh Cloud');
    if (lastRefreshBtnHtml !== refreshHtml) { lastRefreshBtnHtml = refreshHtml; btnRefreshCloud.innerHTML = refreshHtml; }
    const validShareable = ((d.accounts || []).filter(function (a) { return !a.expired; })).length;
    if (btnShareCloud) btnShareCloud.disabled = state.busy || cloudDirty || !cloudShareConsent || !cloudShareConsent.checked || validShareable === 0;
    const launchHtml = state.launching ? '<i data-lucide="loader"></i>' + L('\u6b63\u5728\u542f\u52a8\u2026', 'Launching\u2026') : '<i data-lucide="play"></i>' + L('\u542f\u52a8\u6e38\u620f', 'Launch Game');
    if (lastLaunchBtnHtml !== launchHtml) { lastLaunchBtnHtml = launchHtml; btnLaunch.innerHTML = launchHtml; }
    btnLaunch.disabled = state.busy || !canLaunch();
    const liveExists = !!d.liveUserInfoExists;
    if (btnResetLive) btnResetLive.disabled = state.busy || !d.gameExists || !liveExists || d.gameRunning || d.sessionActive;
    refreshIcons();
  }

  function syncCloudInput(data) {
    if (!cloudDirty && document.activeElement !== cloudSources) {
      cloudSources.value = data.cloudSourceText || '';
    }
  }

  function accountRowHtml(a, selected) {
    const badges =
      '<span class="badge ' + (a.source === 'local' ? 'badge-blue' : 'badge-green') + '">' + esc(sourceLabel(a)) +
      (a.hasLocal && a.hasCloud && a.source === 'cloud' ? ' + ' + L('\u672c\u5730', 'Local') : '') + '</span>' +
      (a.expired ? '<span class="badge badge-amber">' + L('\u5df2\u8fc7\u671f', 'Expired') + '</span>' : '') +
      modCountBadgeHtml(a);
    const delTip = L('\u5220\u9664\u672c\u5730\u5bfc\u5165\u8d26\u53f7', 'Delete local imported account');
    const shareTip = L('\u5206\u4eab\u6b64\u8d26\u53f7', 'Share this account');
    const side = (selected ? selectedMarkHtml() : '') +
      '<button class="icon-btn" data-mods="' + esc(a.key) + '" title="' + esc(L('\u5df2\u8d2d\u4ed8\u8d39 MOD', 'Owned paid MODs')) + '" aria-label="' + esc(L('\u5df2\u8d2d\u4ed8\u8d39 MOD', 'Owned paid MODs')) + '"><i data-lucide="package"></i></button>' +
      (!a.expired ? '<button class="icon-btn" data-share="' + esc(a.key) + '" title="' + esc(shareTip) + '" aria-label="' + esc(shareTip) + '"><i data-lucide="share-2"></i></button>' : '') +
      (a.hasLocal ? '<button class="icon-btn" data-del="' + esc(a.key) + '" title="' + esc(delTip) + '" aria-label="' + esc(delTip) + '"><i data-lucide="trash-2"></i></button>' : '');
    return '<div class="mod-row account-row' + (selected ? ' selected' : '') + (a.expired ? ' expired-row' : '') + '" data-key="' + esc(a.key) + '" data-name="' + esc(a.name) + '">' +
      '<div class="mod-ico">' + L('\u8d26', 'A') + '</div>' +
      '<div class="mod-meta-block">' +
        '<div class="mod-name"><span class="account-name" data-name-text title="' + esc(L('\u53cc\u51fb\u91cd\u547d\u540d', 'Double-click to rename')) + '">' + esc(accountName(a.name)) + '</span>' +
          '<button class="rename-btn" type="button" title="' + esc(L('\u91cd\u547d\u540d', 'Rename')) + '" data-rename><i data-lucide="pencil"></i></button>' + badges +
        '</div>' +
        '<div class="mod-meta">' + L('\u8d26\u53f7 ', 'Account ') + esc(a.subMasked) + ' \u00b7 ' + L('\u5230\u671f ', 'Expires ') + esc(a.expiresAt) + ' \u00b7 ' + esc(remainingText(a)) + '</div>' +
      '</div>' +
      '<div class="mod-side" data-row-side>' + side + '</div>' +
    '</div>';
  }

  function render(data) {
    state.data = data || {};
    const d = state.data;
    applyI18n();
    updateWindowState(!!d.windowMaximized);
    const accounts = d.accounts || [];
    const selected = getSelected(d);
    const gameOk = !!d.gameExists;
    const localCount = accounts.filter(function (a) { return !!a.hasLocal; }).length;
    const running = !!d.gameRunning || !!d.sessionActive;

    if (statusPill) statusPill.classList.toggle('running', running);
    if (statusText) statusText.textContent = running ? L('\u6e38\u620f\u8fd0\u884c\u4e2d', 'Game running') : L('\u6e38\u620f\u672a\u8fd0\u884c', 'Game not running');

    if (localCountBadge) localCountBadge.innerHTML = '<span class="dot green"></span>' + L(localCount + ' \u4e2a\u672c\u5730\u8d26\u53f7', localCount + ' local account' + (localCount === 1 ? '' : 's'));
    if (poolCountBadge) poolCountBadge.textContent = L(accounts.length + ' \u4e2a\u8d26\u53f7', accounts.length + ' account' + (accounts.length === 1 ? '' : 's'));
    if (poolSummary) {
      poolSummary.textContent = L(accounts.length + ' \u4e2a\u8d26\u53f7 \u00b7 \u70b9\u51fb\u6761\u76ee\u9009\u4e2d\uff0c\u70b9\u51fb\u540d\u79f0\u53ef\u91cd\u547d\u540d', accounts.length + ' account' + (accounts.length === 1 ? '' : 's') + ' \u00b7 Click an item to select; click a name to rename') +
        (d.cloudLastSync ? ' \u00b7 ' + L('\u4e0a\u6b21\u5237\u65b0 ', 'Last refreshed ') + d.cloudLastSync : '');
    }

    const countSig = accounts.map(function (a) {
      const stt = modCountState(a);
      return stt.loading ? 'L' : (stt.error ? 'E' : String(stt.count));
    }).join(',');
    const accSig = accounts.map(function (a) { return [a.key, a.name, a.subMasked, a.expiresAt, a.source, a.hasLocal ? 1 : 0, a.hasCloud ? 1 : 0, a.expired ? 1 : 0, a.selected ? 1 : 0, a.remainingUnits || '', a.remainingDays || ''].join('~'); }).join('|') + '|' + (d.selectedKey || '') + '|' + ui.lang + '|' + countSig;
    if (accountRows && lastAccSig !== accSig) { lastAccSig = accSig; accountRows.innerHTML = accounts.map(function (a) { return accountRowHtml(a, !!(a.selected || (d.selectedKey && a.key === d.selectedKey))); }).join(''); }
    if (accountEmpty) accountEmpty.hidden = accounts.length !== 0 || !!(accountModSearch && String(accountModSearch.value || '').trim());
    renderAllModsSearch();
    const accKeySig = accounts.map(function (a) { return [a.key, a.expired ? 1 : 0, a.hasLocal ? 1 : 0, a.hasCloud ? 1 : 0].join(':'); }).join('|');
    if (accKeySig !== lastAccountsKeySig) {
      lastAccountsKeySig = accKeySig;
      if (accounts.length) loadAllMods();
      else { modsAll = { accounts: [] }; modsAllLoaded = true; modsAllLoading = false; modsAllError = ''; modsAllPromise = null; }
    }

    const selSig = selected ? [selected.key, selected.name, selected.source, selected.subMasked, selected.expiresAt, selected.expired ? 1 : 0, ui.lang].join('~') : ('none|' + ui.lang);
    if (lastSelSig !== selSig) { lastSelSig = selSig;
    if (selected) {
      const srcBadge = '<span class="badge ' + (selected.source === 'local' ? 'badge-blue' : 'badge-green') + '">' + esc(sourceLabel(selected)) + '</span>';
      const sideLabel = selected.source === 'local' ? L('\u672c\u5730\u8d26\u53f7', 'Local account') : L('\u4e91\u7aef\u8d26\u53f7', 'Cloud account');
      if (selected.expired) {
        selectedBox.innerHTML =
          '<div class="sb-main"><div class="sb-name">' + esc(accountName(selected.name)) + '<span class="badge badge-amber">' + L('\u5df2\u8fc7\u671f', 'Expired') + '</span>' + srcBadge + '</div>' +
          '<div class="sb-desc">' + L('\u8d26\u53f7 ', 'Account ') + esc(selected.subMasked) + L(' \u00b7 \u5df2\u4e8e ', ' \u00b7 expired at ') + esc(selected.expiresAt) + L(' \u5230\u671f\uff0c\u65e0\u6cd5\u7528\u4e8e\u542f\u52a8\u3002', ' and cannot be used to launch.') + '</div></div>' +
          '<div class="sb-side">' + L('\u8bf7\u91cd\u65b0\u5bfc\u5165<br>\u6216\u5237\u65b0\u4e91\u7aef', 'Re-import or<br>refresh cloud') + '</div>';
      } else {
        selectedBox.innerHTML =
          '<div class="sb-main"><div class="sb-name">' + esc(accountName(selected.name)) + srcBadge + '</div>' +
          '<div class="sb-desc">' + L('\u8d26\u53f7 ', 'Account ') + esc(selected.subMasked) + ' \u00b7 ' + L('\u5230\u671f ', 'Expires ') + esc(selected.expiresAt) + ' \u00b7 ' + esc(remainingText(selected)) + '</div></div>' +
          '<div class="sb-side">' + esc(sideLabel) + '</div>';
      }
    } else {
      selectedBox.innerHTML =
        '<div class="sb-main"><div class="sb-name">' + L('\u672a\u9009\u62e9\u8d26\u53f7', 'No account selected') + '</div>' +
        '<div class="sb-desc">' + L('\u8bf7\u5728\u5de6\u4fa7\u8d26\u53f7\u5217\u8868\u4e2d\u9009\u62e9\u4e00\u4e2a\u8d26\u53f7', 'Select an account from the list on the left') + '</div></div>' +
        '<div class="sb-side">' + L('\u672a\u9009\u62e9', 'None') + '</div>';
    }
    }

    const gameDir = d.gameDir || '';
    if (d.gameExe) gamePath.textContent = gameDir || L('\u672a\u8bc6\u522b\u6e38\u620f\u76ee\u5f55', 'Game folder not detected');
    else gamePath.textContent = L('\u672a\u627e\u5230\u6e38\u620f\u76ee\u5f55\uff0c\u8bf7\u70b9\u51fb\u300c\u66f4\u6539\u300d\u9009\u62e9', 'Game folder not found. Click Change to select it.');
    gamePath.title = d.gameExe ? (gameDir || '') : '';

    let hint = '';
    if (running) hint = L('\u6e38\u620f\u8fd0\u884c\u4e2d\uff0c\u9000\u51fa\u6e38\u620f\u540e\u53ef\u518d\u6b21\u542f\u52a8', 'The game is running. Exit the game before launching again.');
    else if (!gameOk) hint = L('\u8bf7\u5148\u70b9\u51fb\u300c\u66f4\u6539\u300d\u9009\u62e9\u6e38\u620f\u6839\u76ee\u5f55', 'Click Change to select the game root folder first.');
    else if (selected && selected.expired) hint = L('\u6240\u9009\u8d26\u53f7\u5df2\u8fc7\u671f\uff0c\u8bf7\u91cd\u65b0\u5bfc\u5165/\u5237\u65b0\u6216\u6539\u9009\u5176\u4ed6\u8d26\u53f7', 'The selected account has expired. Re-import/refresh or choose another account.');
    else if (selected) hint = L('\u5c06\u4f7f\u7528\u300c' + accountName(selected.name) + '\u300d\u542f\u52a8\u6e38\u620f', 'Will launch with "' + accountName(selected.name) + '"');
    else hint = L('\u8bf7\u5148\u5728\u5de6\u4fa7\u8d26\u53f7\u5217\u8868\u4e2d\u9009\u62e9\u4e00\u4e2a\u8d26\u53f7', 'Select an account from the left list first');
    launchHint.textContent = hint;

    const liveExists = !!d.liveUserInfoExists;
    if (liveStateBadge) {
      liveStateBadge.textContent = liveExists ? L('\u5f53\u524d\u5b58\u5728', 'Present') : L('\u5df2\u6e05\u9664', 'Cleared');
      liveStateBadge.className = 'badge ' + (liveExists ? 'badge-green' : 'badge-amber');
    }

    syncCloudInput(d);
    const cm = d.cloudMessage || '';
    if (d.cloudBuiltin) {
      if (cm.indexOf('\u5931\u8d25') >= 0) {
        let extra = '';
        if (d.cloudLastSync && cm.indexOf(d.cloudLastSync) < 0) extra = ' \u00b7 ' + L('\u4e0a\u6b21\u6210\u529f\u5237\u65b0 ', 'Last successful refresh ') + d.cloudLastSync;
        cloudStatus.textContent = localizeCloudMessage(cm) + extra;
      } else {
        cloudStatus.textContent = d.cloudLastSync
          ? L('\u5df2\u542f\u7528\u5185\u7f6e\u516c\u5f00\u4e91\u7aef\u6e05\u5355\uff08\u56fd\u5185\u955c\u50cf\u4f18\u5148\uff09 \u00b7 \u5df2\u8fde\u63a5 GitHub \u5171\u4eab\u6c60', 'Built-in public cloud list enabled (domestic mirrors first) \u00b7 Connected to the GitHub shared pool')
          : L('\u5df2\u542f\u7528\u5185\u7f6e\u516c\u5f00\u4e91\u7aef\u6e05\u5355\uff08\u56fd\u5185\u955c\u50cf\u4f18\u5148\uff09', 'Built-in public cloud list enabled (domestic mirrors first)');
      }
    } else if (cm) {
      let extra = '';
      if (d.cloudLastSync && cm.indexOf(d.cloudLastSync) < 0) extra = ' \u00b7 ' + L('\u4e0a\u6b21\u6210\u529f\u5237\u65b0 ', 'Last successful refresh ') + d.cloudLastSync;
      cloudStatus.textContent = localizeCloudMessage(cm) + extra;
    } else if (!d.cloudConfigured) {
      cloudStatus.textContent = L('\u672a\u914d\u7f6e\u4e91\u7aef\u6e05\u5355\u5730\u5740', 'No cloud list address configured');
    } else if (d.cloudLastSync) {
      cloudStatus.textContent = L('\u4e0a\u6b21\u5237\u65b0\uff1a', 'Last refreshed: ') + d.cloudLastSync;
    } else {
      cloudStatus.textContent = L('\u5730\u5740\u5df2\u4fdd\u5b58\uff0c\u5c1a\u672a\u5237\u65b0', 'Addresses saved, not refreshed yet');
    }
    updateBusy();
  }

  function selectKey(key) {
    if (state.busy || !state.data || !key) return;
    if (state.data.selectedKey === key) return;
    api('account.select', { key: key }).then(render).catch(function (e) { showToast(localizeHostMessage(e.message) || L('\u9009\u62e9\u8d26\u53f7\u5931\u8d25', 'Failed to select account')); });
  }

  function startRename(row) {
    const key = row.getAttribute('data-key');
    const nameEl = row.querySelector('[data-name-text]');
    if (!nameEl || row.querySelector('.account-name-input')) return;
    const current = row.getAttribute('data-name') || nameEl.textContent;
    const input = document.createElement('input');
    input.className = 'account-name-input';
    input.type = 'text';
    input.maxLength = 12;
    const currentDisplay = accountName(current);
    input.value = currentDisplay;
    input.setAttribute('aria-label', L('\u8d26\u53f7\u540d\u79f0', 'Account name'));
    nameEl.style.display = 'none';
    nameEl.parentNode.insertBefore(input, nameEl.nextSibling);
    let finished = false;
    function cleanup() {
      if (input.parentNode) input.parentNode.removeChild(input);
      nameEl.style.display = '';
    }
    function commit() {
      if (finished) return;
      finished = true;
      let val = (input.value || '').replace(/\s+/g, ' ').trim();
      cleanup();
      if (!val) { showToast(L('\u540d\u79f0\u4e0d\u80fd\u4e3a\u7a7a', 'Name cannot be empty')); return; }
      if (val.length > 12) val = val.slice(0, 12);
      if (val === current || val === currentDisplay) return;
      const sendName = canonicalAccountName(val);
      const shownName = accountName(sendName);
      nameEl.textContent = shownName;
      api('account.rename', { key: key, name: sendName }).then(function (d) {
        render(d);
        showToast(L('\u5df2\u91cd\u547d\u540d\u4e3a\u300c' + shownName + '\u300d', 'Renamed to "' + shownName + '"'));
      }).catch(function (e) {
        nameEl.textContent = currentDisplay;
        showToast(localizeHostMessage(e.message) || L('\u91cd\u547d\u540d\u5931\u8d25', 'Rename failed'));
      });
    }
    function cancel() {
      if (finished) return;
      finished = true;
      cleanup();
    }
    input.addEventListener('click', function (e) { e.stopPropagation(); });
    input.addEventListener('dblclick', function (e) { e.stopPropagation(); });
    input.addEventListener('keydown', function (e) {
      e.stopPropagation();
      if (e.key === 'Enter') { e.preventDefault(); commit(); }
      else if (e.key === 'Escape') { e.preventDefault(); cancel(); }
    });
    input.addEventListener('blur', function () { commit(); });
    setTimeout(function () { input.focus(); input.select(); }, 0);
  }

  if (accountRows) {
    accountRows.addEventListener('click', function (e) {
      const del = e.target.closest('[data-del]');
      if (del) {
        e.stopPropagation();
        confirmRemoveLocal(del.getAttribute('data-del'));
        return;
      }
      const modsBtn = e.target.closest('[data-mods]');
      if (modsBtn) {
        e.stopPropagation();
        openOwnedMods(modsBtn.getAttribute('data-mods'));
        return;
      }
      const shareBtn = e.target.closest('[data-share]');
      if (shareBtn) {
        e.stopPropagation();
        confirmShareAccount(shareBtn.getAttribute('data-share'));
        return;
      }
      const renameBtn = e.target.closest('[data-rename]');
      if (renameBtn) {
        e.stopPropagation();
        startRename(renameBtn.closest('.account-row'));
        return;
      }
      if (e.target.closest('.account-name-input')) return;
      const row = e.target.closest('.account-row');
      if (row) selectKey(row.getAttribute('data-key') || '');
    });
    accountRows.addEventListener('dblclick', function (e) {
      const nameEl = e.target.closest('[data-name-text]');
      if (nameEl) {
        e.stopPropagation();
        startRename(nameEl.closest('.account-row'));
      }
    });
  }

  function ownedModRowsHtml(mods) {
    let html = '';
    mods.forEach(function (m) {
      const dup = m.duplicateCount > 0 ? ' <span class="badge badge-amber" title="' + esc(L('\u4e0e ' + m.duplicateCount + ' \u4e2a\u5176\u4ed6\u8d26\u53f7\u91cd\u590d', 'Duplicate on ' + m.duplicateCount + ' other account' + (m.duplicateCount === 1 ? '' : 's'))) + '">' + esc(L('\u91cd\u590d', 'Duplicate')) + '</span>' : '';
      html += '<div class="mod-row">' + modLogoHtml(m) +
        '<div class="mod-meta-block"><div class="mod-name">' + esc(m.name || ('MOD ' + m.id)) + ' <span class="badge badge-blue">' + esc(L('\u4ed8\u8d39', 'Paid')) + '</span>' + dup + '</div>' +
        '<div class="mod-meta">ID ' + esc(m.id) + '</div></div></div>';
    });
    return html;
  }

  function renderOwnedModsList() {
    const listEl = $('ownedModList');
    const summaryEl = $('ownedModSummary');
    const inputEl = $('ownedModSearchInput');
    const clearEl = $('ownedModSearchClear');
    if (!listEl) return;
    const q = inputEl ? String(inputEl.value || '').trim().toLowerCase() : '';
    if (clearEl) clearEl.hidden = !q;
    const total = ownedModsCurrent.length;
    if (!total) {
      if (summaryEl) summaryEl.textContent = '';
      listEl.innerHTML = '<div class="owned-mod-empty">' + L('\u8be5\u8d26\u53f7\u6682\u65e0\u5df2\u8d2d\u4ed8\u8d39 MOD\u3002', 'This account has no owned paid MODs.') + '</div>';
      return;
    }
    const matched = ownedModsCurrent.filter(function (m) {
      return !q || String(m.name || '').toLowerCase().indexOf(q) >= 0 || String(m.id).toLowerCase().indexOf(q) >= 0;
    });
    if (summaryEl) {
      const dupCount = ownedModsCurrent.filter(function (m) { return m.duplicateCount > 0; }).length;
      summaryEl.innerHTML = L('\u663e\u793a <b>' + matched.length + '</b> / ' + total + ' \u4e2a\u4ed8\u8d39 MOD', 'Showing <b>' + matched.length + '</b> / ' + total + ' paid MODs') + (dupCount ? ' \u00b7 <span class="dup-text">' + L('\u5176\u4e2d ' + dupCount + ' \u4e2a\u4e0e\u5176\u4ed6\u8d26\u53f7\u91cd\u590d', dupCount + ' duplicated on other accounts') + '</span>' : '');
    }
    if (!matched.length) {
      listEl.innerHTML = '<div class="owned-mod-empty">' + L('\u6ca1\u6709\u627e\u5230\u5339\u914d\u7684\u5df2\u8d2d MOD\u3002', 'No matching paid MODs.') + '</div>';
      return;
    }
    listEl.innerHTML = ownedModRowsHtml(matched);
  }

  function bindOwnedModSearch() {
    const inputEl = $('ownedModSearchInput');
    const clearEl = $('ownedModSearchClear');
    if (inputEl) {
      inputEl.addEventListener('input', renderOwnedModsList);
      inputEl.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') { e.stopPropagation(); inputEl.value = ''; renderOwnedModsList(); inputEl.focus(); }
      });
    }
    if (clearEl) clearEl.addEventListener('click', function () {
      if (inputEl) { inputEl.value = ''; renderOwnedModsList(); inputEl.focus(); }
    });
  }

  function openOwnedModsLoading(key, badgeText) {
    openModal({
      icon: 'package',
      title: L('\u5df2\u8d2d\u4ed8\u8d39 MOD', 'Owned Paid MODs'),
      panelClass: 'medium mods-modal',
      titleBadgeHtml: '<span class="badge badge-blue" id="ownedModsCountBadge">' + esc(badgeText || L('\u67e5\u8be2\u4e2d', 'Loading')) + '</span>',
      bodyHtml: '<div class="confirm-card"><div class="confirm-text">' + L('\u6b63\u5728\u67e5\u8be2\u8be5\u8d26\u53f7\u7684\u5df2\u8d2d\u4ed8\u8d39 MOD\u2026', 'Loading owned paid MODs for this account...') + '</div></div>',
      buttons: [{ label: L('\u5173\u95ed', 'Close'), cls: 'btn btn-outline btn-sm', icon: 'x', onclick: closeModal }]
    });
  }

  function showOwnedModsModal(key, entry) {
    const mods = (entry && entry.mods) ? entry.mods : [];
    const err = (entry && (entry.error || entry.err)) ? (entry.error || entry.err) : '';
    ownedModsCurrent = mods.slice();
    const badgeHtml = (err && !mods.length)
      ? '<span class="badge badge-amber" id="ownedModsCountBadge">' + esc(L('\u67e5\u8be2\u5931\u8d25', 'Failed')) + '</span>'
      : '<span class="badge badge-green" id="ownedModsCountBadge">' + esc(L(mods.length + ' \u4e2a', mods.length + ' MODs')) + '</span>';
    const a = accountByKey(key);
    const accHtml = a ? '<div class="mod-modal-account"><span class="badge ' + (a.source === 'local' ? 'badge-blue' : 'badge-green') + '">' + esc(sourceLabel(a)) + '</span><span class="preview-name">' + esc(accountName(a.name)) + '</span><span class="modal-sub">' + L('\u8d26\u53f7 ', 'Account ') + esc(a.subMasked) + '</span></div>' : '';
    const bodyHtml = accHtml +
      '<div class="search-box mod-search"><i data-lucide="search"></i><input id="ownedModSearchInput" type="text" autocomplete="off" placeholder="' + esc(L('\u641c\u7d22\u8be5\u8d26\u53f7\u7684\u5df2\u8d2d MOD\uff08\u540d\u79f0\u6216 ID\uff09', 'Search paid MODs of this account (name or ID)')) + '"><button class="search-clear" id="ownedModSearchClear" type="button" hidden aria-label="' + esc(L('\u6e05\u7a7a\u641c\u7d22', 'Clear search')) + '"><i data-lucide="x"></i></button></div>' +
      '<div class="search-summary" id="ownedModSummary"></div>' +
      '<div class="owned-mod-list" id="ownedModList"></div>';
    openModal({
      icon: 'package',
      title: L('\u5df2\u8d2d\u4ed8\u8d39 MOD', 'Owned Paid MODs'),
      panelClass: 'medium mods-modal',
      titleBadgeHtml: badgeHtml,
      bodyHtml: bodyHtml,
      buttons: [{ label: L('\u5173\u95ed', 'Close'), cls: 'btn btn-outline btn-sm', icon: 'x', onclick: closeModal }]
    });
    bindOwnedModSearch();
    if (err && !mods.length) {
      const listEl = $('ownedModList');
      if (listEl) listEl.innerHTML = '<div class="owned-mod-empty">' + esc(localizeHostMessage(err) || err || L('\u67e5\u8be2\u5931\u8d25', 'Query failed')) + '</div>';
      const summaryEl = $('ownedModSummary');
      if (summaryEl) summaryEl.textContent = '';
    } else {
      renderOwnedModsList();
    }
  }

  function ownedModsModalOpen() {
    return !!(modalHost && modalHost.querySelector('.mods-modal'));
  }

  function fallbackOwnedModsList(key) {
    api('mods.list', { key: key }).then(function (res) {
      const mods = (res && res.mods) || [];
      modsByKey[key] = { key: key, name: (res && res.accountName) || '', mods: mods, error: '' };
      if (ownedModsModalOpen()) showOwnedModsModal(key, modsByKey[key]);
      if (state.data) render(state.data);
      renderAllModsSearch();
    }).catch(function (e) {
      const msg = localizeHostMessage(e.message) || e.message || L('\u67e5\u8be2\u5931\u8d25', 'Query failed');
      modsByKey[key] = { key: key, name: '', mods: [], error: msg };
      if (ownedModsModalOpen()) showOwnedModsModal(key, modsByKey[key]);
      if (state.data) render(state.data);
      renderAllModsSearch();
    });
  }

  function openOwnedMods(key) {
    if (state.busy) return;
    const entry = modsAllEntry(key);
    if (entry) { showOwnedModsModal(key, entry); return; }
    if (modsAllLoading || modsAllPromise) {
      openOwnedModsLoading(key);
      const pending = modsAllPromise;
      if (pending) pending.then(function () {
        const e2 = modsAllEntry(key);
        if (e2) { if (ownedModsModalOpen()) showOwnedModsModal(key, e2); }
        else if (ownedModsModalOpen()) fallbackOwnedModsList(key);
      });
      else fallbackOwnedModsList(key);
      return;
    }
    openOwnedModsLoading(key);
    loadAllMods().then(function () {
      const e2 = modsAllEntry(key);
      if (e2) { if (ownedModsModalOpen()) showOwnedModsModal(key, e2); }
      else if (ownedModsModalOpen()) fallbackOwnedModsList(key);
    });
  }

  function confirmShareAccount(key) {
    if (state.busy) return;
    const accounts = (state.data && state.data.accounts) || [];
    let target = null;
    accounts.forEach(function (a) { if (a.key === key) target = a; });
    if (!target) return;
    if (target.expired) {
      showToast(L('\u8be5\u8d26\u53f7\u5df2\u8fc7\u671f\uff0c\u65e0\u6cd5\u5206\u4eab', 'This account has expired and cannot be shared'));
      return;
    }
    const body =
      '<div class="confirm-card">' +
        '<div class="preview-name">' + esc(accountName(target.name)) + ' <span class="badge badge-green">' + L('\u5c06\u5206\u4eab', 'To share') + '</span></div>' +
        '<div class="confirm-text" style="margin-top:6px">' + L('\u8d26\u53f7 ', 'Account ') + esc(target.subMasked) + ' \u00b7 ' + L('\u5230\u671f ', 'Expires ') + esc(target.expiresAt) + '</div>' +
      '</div>' +
      '<div class="confirm-card">' +
        '<div class="confirm-text">' + L('\u786e\u8ba4\u540e\uff0c\u672c\u673a\u4f1a\u628a\u8be5\u8d26\u53f7\u7684\u767b\u5f55\u51ed\u636e<b>\u52a0\u5bc6</b>\u540e\u53d1\u9001\u5230\u7ba1\u7406\u5458\u90ae\u7bb1\uff1b\u53ea\u6709\u7ba1\u7406\u5458\u80fd\u89e3\u5bc6\u5e76\u6821\u9a8c\u6709\u6548\u671f\u3002\u6821\u9a8c\u901a\u8fc7\u540e\uff0c\u8be5\u8d26\u53f7\u4f1a\u52a0\u5165<b>\u516c\u5f00\u4e91\u7aef\u6e05\u5355</b>\uff0c\u5176\u4ed6\u4f7f\u7528\u8be5\u6e05\u5355\u7684\u7528\u6237\u4e5f\u53ef\u4ee5\u4f7f\u7528\uff0c\u76f4\u5230\u51ed\u636e\u8fc7\u671f\u3002', 'After confirmation, this device sends the account credential <b>encrypted</b> to the administrator mailbox. Only the administrator can decrypt and verify it. Once verified, the account is added to the <b>public cloud list</b>, so other users of that list can also use it until the credential expires.') + '</div>' +
        '<div class="risk-note"><b>' + L('\u5206\u4eab\u5373\u9ed8\u8ba4\u627f\u62c5\u98ce\u9669\uff1a', 'Sharing is at your own risk: ') + '</b>' + L('\u8d26\u53f7\u5c06\u88ab\u516c\u5f00\u5171\u4eab\uff0c\u53ef\u80fd\u51fa\u73b0\u88ab\u4ed6\u4eba\u4f7f\u7528\u3001\u51ed\u636e\u5931\u6548\u7b49\u60c5\u51b5\u3002\u70b9\u51fb\u201c\u786e\u8ba4\u5206\u4eab\u201d\u5373\u8868\u793a\u4f60\u5df2\u4e86\u89e3\u5e76\u81ea\u613f\u627f\u62c5\u7531\u6b64\u5e26\u6765\u7684\u5168\u90e8\u98ce\u9669\u3002', 'The account will be shared publicly and may be used by others or have its credentials invalidated. By clicking "Share", you acknowledge and voluntarily accept all risks.') + '</div>' +
      '</div>';
    openModal({
      icon: 'share-2',
      title: L('\u5206\u4eab\u6b64\u8d26\u53f7', 'Share This Account'),
      panelClass: 'medium',
      showClose: false,
      dismissible: false,
      bodyHtml: body,
      buttons: [
        { label: L('\u53d6\u6d88', 'Cancel'), cls: 'btn btn-outline btn-sm', icon: 'x', onclick: closeModal },
        { label: L('\u786e\u8ba4\u5206\u4eab', 'Share'), cls: 'btn btn-primary btn-sm', icon: 'send', onclick: function () {
          closeModal();
          state.busy = true; updateBusy();
          api('account.share', { key: key }).then(function (prep) {
            if (!prep || !prep.ciphertext) throw new Error(L('\u5206\u4eab\u5185\u5bb9\u751f\u6210\u5931\u8d25', 'Failed to prepare the share payload'));
            return fetch('https://api.web3forms.com/submit', {
              method: 'POST',
              headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
              body: JSON.stringify({
                access_key: '439ebb63-1080-49a7-b792-677ba4e2d7c2',
                subject: 'ASHBY-ACCOUNT-SHARE',
                from_name: 'Ashby \u8d26\u53f7\u5206\u4eab',
                message: prep.ciphertext
              }),
              cache: 'no-store'
            }).then(function (resp) {
              return resp.json().catch(function () { return null; }).then(function (json) {
                if (!resp.ok || !json || json.success !== true) throw new Error(L('\u5206\u4eab\u670d\u52a1\u8fd4\u56de\u5931\u8d25\uff0c\u8bf7\u7a0d\u540e\u91cd\u8bd5', 'The sharing service returned an error'));
              });
            });
          }).then(function () {
            state.busy = false; updateBusy();
            showToast(L('\u5df2\u52a0\u5bc6\u53d1\u9001\uff0c\u7b49\u5f85\u6821\u9a8c\u5e76\u52a0\u5165\u4e91\u7aef\u6e05\u5355', 'Encrypted and sent; waiting for verification and cloud upload'));
          }).catch(function (e) {
            state.busy = false; updateBusy();
            const msg = e && e.message ? String(e.message) : '';
            if (/^Failed to fetch|NetworkError|Load failed/i.test(msg)) {
              showToast(L('\u53d1\u9001\u5931\u8d25\uff0c\u8bf7\u68c0\u67e5\u7f51\u7edc\u8fde\u63a5\u540e\u91cd\u8bd5', 'Send failed. Check the network connection'));
            } else {
              showToast(localizeHostMessage(msg) || L('\u5206\u4eab\u5931\u8d25', 'Share failed'));
            }
          });
        } }
      ]
    });
  }

  function confirmRemoveLocal(key) {
    const accounts = (state.data && state.data.accounts) || [];
    let target = null;
    accounts.forEach(function (a) { if (a.key === key) target = a; });
    if (!target) return;
    const body =
      '<div class="confirm-card">' +
        '<div class="preview-name">' + esc(accountName(target.name)) + ' <span class="badge badge-blue">' + L('\u672c\u5730\u5bfc\u5165', 'Local import') + '</span></div>' +
        '<div class="confirm-text" style="margin-top:6px">' + L('\u8d26\u53f7 ', 'Account ') + esc(target.subMasked) + L(' \u00b7 \u53ea\u5220\u9664\u672c\u673a\u4fdd\u5b58\u7684\u672c\u5730\u5bfc\u5165\u51ed\u636e\u3002\u82e5\u4e91\u7aef\u4ecd\u63d0\u4f9b\u8be5\u8d26\u53f7\uff0c\u5b83\u4f1a\u7ee7\u7eed\u4fdd\u7559\u5728\u8d26\u53f7\u5217\u8868\u4e2d\u3002', ' \u00b7 Only the local imported credential stored on this computer is deleted. If the cloud list still provides this account, it remains in the account list.') + '</div>' +
      '</div>';
    openModal({
      icon: 'trash-2',
      title: L('\u5220\u9664\u672c\u5730\u5bfc\u5165\u8d26\u53f7', 'Delete Local Imported Account'),
      showClose: false,
      bodyHtml: body,
      buttons: [
        { label: L('\u53d6\u6d88', 'Cancel'), cls: 'btn btn-outline btn-sm', onclick: closeModal },
        { label: L('\u786e\u8ba4\u5220\u9664', 'Delete'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: function () {
          closeModal();
          state.busy = true; updateBusy();
          api('account.removeLocal', { key: key }).then(function (d) {
            state.busy = false; render(d); showToast(L('\u5df2\u5220\u9664\u672c\u5730\u5bfc\u5165\u8d26\u53f7', 'Local imported account deleted'));
          }).catch(function (e) {
            state.busy = false; updateBusy(); showToast(localizeHostMessage(e.message) || L('\u5220\u9664\u5931\u8d25', 'Delete failed'));
          });
        } }
      ]
    });
  }

  if (btnResetLive) {
    btnResetLive.addEventListener('click', function () {
      if (state.busy) return;
      const body =
        '<div class="confirm-card">' +
          '<div class="confirm-text">' + L('\u5220\u9664\u5f53\u524d\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6\u540e\uff0c\u4e0b\u6b21\u542f\u52a8\u65f6\u4f1a\u91cd\u65b0\u8fdb\u884c\u672c\u5730\u8ba4\u8bc1\uff0c\u6062\u590d\u4f7f\u7528\u539f\u6709\u8d26\u53f7\u3002', 'After deleting the current local login session file, local authentication will run again on next launch and use the original account.') + '</div>' +
        '</div>' +
        '<div class="confirm-card">' +
          '<div class="confirm-text">' + L('\u53ea\u5220\u9664\u8fd9\u4e00\u4e2a\u672c\u5730\u4f1a\u8bdd\u6587\u4ef6\uff0c\u4e0d\u4f1a\u5220\u9664\u8d26\u53f7\u6c60\u91cc\u5df2\u5bfc\u5165\u7684\u51ed\u636e\uff0c\u4e5f\u4e0d\u4f1a\u5f71\u54cd\u4e91\u7aef\u6e05\u5355\u3002', 'Only this local session file is deleted. Imported credentials in the account pool and the cloud list are not affected.') + '</div>' +
        '</div>';
      openModal({
        icon: 'user-round-x',
        title: L('\u6e05\u9664\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6', 'Clear Local Login Session'),
        showClose: false,
        bodyHtml: body,
        buttons: [
          { label: L('\u53d6\u6d88', 'Cancel'), cls: 'btn btn-outline btn-sm', onclick: function () { closeModal(); } },
          { label: L('\u786e\u8ba4\u5220\u9664', 'Delete'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: function () {
            closeModal();
            state.busy = true; updateBusy();
            api('live.delete').then(function (d) {
              state.busy = false; render(d);
              showToast((d && d.liveDeleted === false) ? L('\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6\u4e0d\u5b58\u5728\uff0c\u65e0\u9700\u5220\u9664', 'Local login session file does not exist; nothing to delete') : L('\u5df2\u5220\u9664\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6', 'Local login session file deleted'));
            }).catch(function (e) {
              state.busy = false; updateBusy(); showToast(localizeHostMessage(e.message) || L('\u5220\u9664\u5931\u8d25', 'Delete failed'));
            });
          } }
        ]
      });
    });
  }

  let updateInfo = null;

  function updateNotesHtml(info, hasUpdate) {
    const text = String((info && info.message) || '').trim();
    let lines = text.split(/\r?\n/).map(function (s) { return s.trim(); }).filter(function (s) { return s.length > 0; });
    if (!lines.length) lines = [hasUpdate ? L('\u53d1\u73b0\u65b0\u7248\u672c\uff0c\u8bf7\u7acb\u5373\u66f4\u65b0', 'A new version is available. Please update now.') : L('\u5f53\u524d\u5df2\u662f\u6700\u65b0\u7248\u672c', 'You are using the latest version.')];
    return lines.map(function (line) { return '<div>' + esc(line) + '</div>'; }).join('');
  }

  function updateSummaryHtml(info) {
    return '<div class="update-summary">' +
      '<div class="update-ver col-old"><span class="update-ver-cap">' + L('\u5f53\u524d\u7248\u672c', 'Current version') + '</span><span class="update-ver-val">' + esc(info.current || state.data && state.data.version || '') + '</span></div>' +
      '<div class="update-arrow"><i data-lucide="arrow-right"></i></div>' +
      '<div class="update-ver col-new"><span class="update-ver-cap">' + L('\u6700\u65b0\u7248\u672c', 'Latest version') + '</span><span class="update-ver-val new">' + esc(info.latest || info.current || '') + '</span></div>' +
    '</div>';
  }

  function openNoUpdateModal(info) {
    const body =
      '<div class="confirm-card">' +
        updateSummaryHtml(info) +
        '<div class="update-notes-title">' + L('\u66f4\u65b0\u8bf4\u660e', 'Release Notes') + '</div>' +
        '<div class="update-notes">' + updateNotesHtml(info, false) + '</div>' +
      '</div>';
    openModal({
      icon: 'refresh-cw',
      title: L('\u7248\u672c\u66f4\u65b0', 'Update'),
      panelClass: 'medium',
      showClose: true,
      bodyHtml: body,
      buttons: [{ label: L('\u786e\u5b9a', 'OK'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: closeModal }]
    });
  }

  function startForcedUpdate() {
    if (!updateInfo || !updateInfo.downloadUrl) return;
    const btn = $('btnDoUpdate');
    if (btn) {
      btn.disabled = true;
      btn.innerHTML = '<i data-lucide="loader"></i>' + L('\u6b63\u5728\u4e0b\u8f7d\u66f4\u65b0\u2026', 'Downloading update\u2026');
      refreshIcons();
    }
    api('update.download', { url: updateInfo.downloadUrl }).then(function (res) {
      if (!res || !res.ready) throw new Error(L('\u66f4\u65b0\u51c6\u5907\u5931\u8d25', 'Failed to prepare update'));
      showToast(L('\u66f4\u65b0\u5df2\u4e0b\u8f7d\uff0c\u6b63\u5728\u91cd\u542f\u2026', 'Update downloaded, restarting\u2026'));
      setTimeout(function () { api('app.exit').catch(function () { }); }, 600);
    }).catch(function (e) {
      if (btn) {
        btn.disabled = false;
        btn.innerHTML = '<i data-lucide="download"></i>' + L('\u7acb\u5373\u66f4\u65b0', 'Update Now');
        refreshIcons();
      }
      showToast(localizeHostMessage(e.message) || L('\u66f4\u65b0\u5931\u8d25', 'Update failed'));
    });
  }

  function openForcedUpdateModal(info) {
    updateInfo = info;
    const hasAsset = !!info.downloadUrl;
    const body =
      '<div class="confirm-card">' +
        '<div class="modal-lead">' + L('\u68c0\u6d4b\u5230\u65b0\u7248\u672c\u3002\u4e3a\u4fdd\u8bc1\u529f\u80fd\u4e0e\u6570\u636e\u517c\u5bb9\uff0c\u672c\u7248\u672c\u5fc5\u987b\u66f4\u65b0\u540e\u624d\u80fd\u7ee7\u7eed\u4f7f\u7528\u3002', 'A new version is available. To keep features and data compatible, this update is required before you can continue.') + '</div>' +
        updateSummaryHtml(info) +
        '<div class="update-notes-title">' + L('\u66f4\u65b0\u8bf4\u660e', 'Release Notes') + '</div>' +
        '<div class="update-notes">' + updateNotesHtml(info, true) + '</div>' +
        (hasAsset ? '' : '<div class="update-notes" style="margin-top:8px"><div>' + L('\u5f53\u524d\u53d1\u5e03\u672a\u9644\u5e26\u53ef\u81ea\u52a8\u5b89\u88c5\u7684\u6587\u4ef6\uff0c\u8bf7\u524d\u5f80 GitHub \u53d1\u5e03\u9875\u4e0b\u8f7d\u5b8c\u6574\u7a0b\u5e8f\u3002', 'This release has no auto-installable file. Please open the GitHub release page to download the full program.') + '</div></div>') +
      '</div>';
    const buttons = hasAsset
      ? [{ label: L('\u7acb\u5373\u66f4\u65b0', 'Update Now'), id: 'btnDoUpdate', cls: 'btn btn-primary btn-sm', icon: 'download', onclick: startForcedUpdate }]
      : [{ label: L('\u524d\u5f80\u53d1\u5e03\u9875', 'Open Release Page'), cls: 'btn btn-primary btn-sm', icon: 'external-link', onclick: function () { api('app.openUrl', { url: info.pageUrl || 'https://github.com/ASH-Prime/ashby/releases' }).catch(function () { }); } }];
    openModal({
      icon: 'download',
      title: L('\u53d1\u73b0\u65b0\u7248\u672c\uff08\u5fc5\u987b\u66f4\u65b0\uff09', 'New Version Required'),
      panelClass: 'medium',
      showClose: false,
      dismissible: false,
      forced: true,
      bodyHtml: body,
      buttons: buttons
    });
  }

  function checkUpdate(silent) {
    if (state.checkingUpdate) return;
    state.checkingUpdate = true;
    if (!silent && btnUpdate) btnUpdate.disabled = true;
    api('update.check').then(function (info) {
      state.checkingUpdate = false;
      if (btnUpdate) btnUpdate.disabled = false;
      info = info || {};
      info.current = info.current || (state.data && state.data.version) || '';
      info.latest = info.latest || info.current;
      if (info.hasUpdate) openForcedUpdateModal(info);
      else if (!silent) openNoUpdateModal(info);
    }).catch(function (e) {
      state.checkingUpdate = false;
      if (btnUpdate) btnUpdate.disabled = false;
      if (!silent) showToast(localizeHostMessage(e.message) || L('\u68c0\u67e5\u66f4\u65b0\u5931\u8d25', 'Update check failed'));
    });
  }

  if (btnUpdate) {
    btnUpdate.addEventListener('click', function () { checkUpdate(false); });
  }

  const DISCLAIMER_SECTIONS = [
    { title: '\u5de5\u5177\u6027\u8d28\u4e0e\u975e\u5b98\u65b9\u58f0\u660e', text: '\u672c\u5de5\u5177\u514d\u8d39\u63d0\u4f9b\uff0c\u4ec5\u7528\u4e8e\u4e2a\u4eba\u5b66\u4e60\u3001\u6280\u672f\u4ea4\u6d41\u53ca\u5408\u6cd5\u62e5\u6709\u7684\u672c\u5730\u6216\u81ea\u5efa\u6d4b\u8bd5\u73af\u5883\u3002\u672c\u5de5\u5177\u4e0e\u4efb\u4f55\u6e38\u620f\u3001\u5e73\u53f0\u3001\u670d\u52a1\u63d0\u4f9b\u65b9\u3001\u5185\u5bb9\u63d0\u4f9b\u65b9\u53ca\u5176\u5173\u8054\u516c\u53f8\u5747\u65e0\u4efb\u4f55\u96b6\u5c5e\u3001\u5408\u4f5c\u3001\u6388\u6743\u3001\u8ba4\u53ef\u6216\u652f\u6301\u5173\u7cfb\uff0c\u4e0d\u4ee3\u8868\u4e0a\u8ff0\u4efb\u4f55\u4e3b\u4f53\uff0c\u4e5f\u4e0d\u5f97\u88ab\u89e3\u91ca\u4e3a\u83b7\u5f97\u5176\u8bb8\u53ef\u3002\u672c\u58f0\u660e\u4e0d\u6784\u6210\u5bf9\u4efb\u4f55\u8fdd\u6cd5\u3001\u8fdd\u89c4\u6216\u8fdd\u53cd\u7b2c\u4e09\u65b9\u89c4\u5219\u884c\u4e3a\u7684\u6388\u6743\u3001\u9f13\u52b1\u6216\u7eb5\u5bb9\u3002' },
    { title: '\u514d\u8d39\u58f0\u660e', text: '\u672c\u5de5\u5177\u4e0d\u6536\u53d6\u4efb\u4f55\u8d39\u7528\uff0c\u4e0d\u63d0\u4f9b\u4ed8\u8d39\u7248\u672c\u3001\u6709\u507f\u670d\u52a1\u6216\u4efb\u4f55\u5f62\u5f0f\u7684\u5546\u4e1a\u4ee3\u7406\u3002\u4efb\u4f55\u4ee5\u672c\u5de5\u5177\u540d\u4e49\u6536\u8d39\u3001\u8981\u6c42\u8f6c\u8d26\u3001\u7d22\u8981\u8d26\u53f7\u5bc6\u7801\u6216\u9a8c\u8bc1\u7801\u7684\u884c\u4e3a\u5747\u4e0e\u4f5c\u8005\u65e0\u5173\uff0c\u8bf7\u6ce8\u610f\u7504\u522b\uff0c\u8c28\u9632\u53d7\u9a97\u3002\u4f5c\u8005\u4e0d\u6388\u6743\u4efb\u4f55\u7b2c\u4e09\u65b9\u4ee5\u672c\u5de5\u5177\u540d\u4e49\u8fdb\u884c\u5546\u4e1a\u6d3b\u52a8\u6216\u4f5c\u51fa\u4efb\u4f55\u627f\u8bfa\u3002' },
    { title: '\u5408\u6cd5\u4f7f\u7528\u4e0e\u5408\u89c4\u8d23\u4efb', text: '\u4f60\u627f\u8bfa\u4ec5\u5c06\u672c\u5de5\u5177\u7528\u4e8e\u5408\u6cd5\u76ee\u7684\uff0c\u5e76\u81ea\u884c\u786e\u4fdd\u4f7f\u7528\u884c\u4e3a\u7b26\u5408\u6240\u5728\u5730\u6cd5\u5f8b\u6cd5\u89c4\u53ca\u7b2c\u4e09\u65b9\u89c4\u5219\u3002\u4f5c\u8005\u4e0d\u63d0\u4f9b\u4efb\u4f55\u6cd5\u5f8b\u3001\u5408\u89c4\u6216\u4f7f\u7528\u5efa\u8bae\uff0c\u4e0d\u4fdd\u8bc1\u672c\u5de5\u5177\u5728\u4f60\u6240\u5728\u5730\u533a\u6216\u6240\u4f7f\u7528\u73af\u5883\u4e2d\u7684\u5408\u6cd5\u6027\u3001\u5408\u89c4\u6027\u6216\u53ef\u7528\u6027\uff1b\u4f60\u5e94\u5728\u4f7f\u7528\u524d\u81ea\u884c\u786e\u8ba4\uff0c\u5e76\u81ea\u884c\u627f\u62c5\u5168\u90e8\u5408\u89c4\u8d23\u4efb\u3002\u672a\u6210\u5e74\u4eba\u5e94\u5728\u76d1\u62a4\u4eba\u966a\u540c\u4e0b\u9605\u8bfb\u672c\u58f0\u660e\u5e76\u53d6\u5f97\u76d1\u62a4\u4eba\u540c\u610f\u540e\u4f7f\u7528\u3002' },
    { title: '\u6570\u636e\u3001\u51ed\u636e\u4e0e\u7528\u6237\u95f4\u7ea0\u7eb7', text: '\u4f60\u5bfc\u5165\u3001\u4fdd\u5b58\u3001\u5206\u4eab\u6216\u4f7f\u7528\u7684\u6240\u6709\u6570\u636e\u3001\u6587\u4ef6\u53ca\u51ed\u636e\u5fc5\u987b\u6765\u6e90\u5408\u6cd5\u4e14\u4f60\u6709\u6743\u4f7f\u7528\u3002\u672c\u5de5\u5177\u6309\u73b0\u6709\u5b9e\u73b0\u91c7\u53d6\u672c\u5730\u5b58\u50a8\u53ca\u65e5\u5fd7\u5904\u7406\u63aa\u65bd\uff0c\u4f46\u4f5c\u8005\u4e0d\u4fdd\u8bc1\u4e0d\u4f1a\u4ea7\u751f\u7f13\u5b58\u3001\u65e5\u5fd7\u3001\u5907\u4efd\u6216\u5176\u4ed6\u672c\u5730\u6b8b\u7559\u6570\u636e\uff0c\u4e0d\u4fdd\u8bc1\u76f8\u5173\u6570\u636e\u7edd\u5bf9\u5b89\u5168\u3001\u4e0d\u88ab\u89c4\u907f\u3001\u4e0d\u88ab\u7834\u574f\u3001\u4e0d\u88ab\u8fd8\u539f\u3001\u4e0d\u88ab\u7b2c\u4e09\u65b9\u83b7\u53d6\u6216\u7edd\u4e0d\u5728\u4efb\u4f55\u60c5\u51b5\u4e0b\u5916\u6cc4\u3002\u56e0\u4f7f\u7528\u7b2c\u4e09\u65b9\u6570\u636e\u3001\u6765\u6e90\u4e0d\u660e\u6587\u4ef6\u6216\u7b2c\u4e09\u65b9\u670d\u52a1\u4ea7\u751f\u7684\u98ce\u9669\u4e0e\u7ea0\u7eb7\uff0c\u7531\u4f60\u81ea\u884c\u627f\u62c5\uff0c\u4e0e\u4f5c\u8005\u65e0\u5173\uff1b\u7b2c\u4e09\u65b9\u4e4b\u95f4\u7684\u8d26\u53f7\u5f52\u5c5e\u3001\u627e\u56de\u3001\u8d22\u4ea7\u7ea0\u7eb7\u7b49\u7531\u5f53\u4e8b\u4eba\u81ea\u884c\u89e3\u51b3\uff0c\u4f5c\u8005\u4e0d\u53c2\u4e0e\u4e5f\u4e0d\u627f\u62c5\u4efb\u4f55\u8d23\u4efb\u3002' },
    { title: '\u529f\u80fd\u884c\u4e3a\u4e0e\u98ce\u9669\u81ea\u62c5', text: '\u672c\u5de5\u5177\u5728\u8fd0\u884c\u8fc7\u7a0b\u4e2d\u53ef\u80fd\u8bfb\u53d6\u3001\u5907\u4efd\u3001\u4fee\u6539\u6216\u5220\u9664\u672c\u5730\u6587\u4ef6\uff0c\u52a0\u8f7d\u6216\u8c03\u6574\u76f8\u5173\u7ec4\u4ef6\uff0c\u542f\u52a8\u672c\u673a\u670d\u52a1\uff0c\u4fee\u6539\u7f51\u7edc\u8bf7\u6c42\u3001\u63a5\u53e3\u5730\u5740\u6216\u542f\u52a8\u53c2\u6570\uff0c\u8bbf\u95ee\u7b2c\u4e09\u65b9\u670d\u52a1\u53ca\u7248\u672c\u66f4\u65b0\u5730\u5740\u3002\u4e0a\u8ff0\u884c\u4e3a\u53ef\u80fd\u5bfc\u81f4\u7a0b\u5e8f\u65e0\u6cd5\u542f\u52a8\u3001\u95ea\u9000\u3001\u6570\u636e\u635f\u574f\u6216\u4e22\u5931\u3001\u914d\u7f6e\u5f02\u5e38\u3001\u7f51\u7edc\u5f02\u5e38\u3001\u8d26\u53f7\u53d7\u9650\u6216\u5c01\u7981\u3001\u8bbe\u5907\u6545\u969c\u53ca\u5176\u4ed6\u76f4\u63a5\u6216\u95f4\u63a5\u635f\u5931\u3002\u662f\u5426\u4f7f\u7528\u672c\u5de5\u5177\u53ca\u5982\u4f55\u4f7f\u7528\u7531\u4f60\u81ea\u884c\u5224\u65ad\uff0c\u4f60\u5e94\u81ea\u884c\u5907\u4efd\u76f8\u5173\u6570\u636e\u5e76\u627f\u62c5\u5168\u90e8\u4f7f\u7528\u98ce\u9669\u3002' },
    { title: '\u7b2c\u4e09\u65b9\u670d\u52a1\u4e0e\u4e0d\u53ef\u6297\u529b', text: '\u672c\u5de5\u5177\u6d89\u53ca\u7684\u4efb\u4f55\u7b2c\u4e09\u65b9\u670d\u52a1\u3001\u5185\u5bb9\u3001\u4e0b\u8f7d\u5730\u5740\u53ca\u66f4\u65b0\u6e90\u5747\u7531\u7b2c\u4e09\u65b9\u63d0\u4f9b\uff0c\u4f5c\u8005\u4e0d\u63a7\u5236\u4e5f\u4e0d\u4fdd\u8bc1\u5176\u771f\u5b9e\u6027\u3001\u5b8c\u6574\u6027\u3001\u5b89\u5168\u6027\u3001\u5408\u6cd5\u6027\u3001\u51c6\u786e\u6027\u3001\u6301\u7eed\u53ef\u7528\u6027\u6216\u672a\u88ab\u7be1\u6539\u3002\u56e0\u63a5\u53e3\u53d8\u66f4\u3001\u670d\u52a1\u4e2d\u65ad\u3001\u7f51\u7edc\u6545\u969c\u3001\u5e73\u53f0\u9650\u5236\u3001\u8bbe\u5907\u6545\u969c\u3001\u4e0d\u53ef\u6297\u529b\u6216\u5176\u4ed6\u975e\u4f5c\u8005\u6240\u80fd\u63a7\u5236\u7684\u539f\u56e0\u5bfc\u81f4\u65e0\u6cd5\u4f7f\u7528\u6216\u4ea7\u751f\u635f\u5931\u7684\uff0c\u4f5c\u8005\u4e0d\u627f\u62c5\u4efb\u4f55\u8d23\u4efb\uff0c\u4e5f\u4e0d\u627f\u8bfa\u6062\u590d\u3001\u9000\u6b3e\u6216\u8865\u507f\u3002' },
    { title: '\u77e5\u8bc6\u4ea7\u6743', text: '\u76f8\u5173\u540d\u79f0\u3001\u56fe\u6807\u3001\u7d20\u6750\u53ca\u5185\u5bb9\u7684\u6743\u5229\u5f52\u5404\u81ea\u6743\u5229\u4eba\u6240\u6709\u3002\u672c\u5de5\u5177\u4e0d\u63d0\u4f9b\u4fb5\u72af\u4ed6\u4eba\u5408\u6cd5\u6743\u76ca\u7684\u5185\u5bb9\uff0c\u4e5f\u4e0d\u9f13\u52b1\u4efb\u4f55\u4fb5\u6743\u6216\u4e0d\u5f53\u4f7f\u7528\u884c\u4e3a\u3002\u5982\u6743\u5229\u4eba\u8ba4\u4e3a\u76f8\u5173\u6750\u6599\u4fb5\u72af\u5176\u5408\u6cd5\u6743\u76ca\uff0c\u53ef\u8054\u7cfb\u4f5c\u8005\u5904\u7406\u3002' },
    { title: '\u9690\u79c1\u4e0e\u672c\u5730\u6570\u636e', text: '\u672c\u5de5\u5177\u53ef\u80fd\u5728\u672c\u673a\u751f\u6210\u65e5\u5fd7\u3001\u7f13\u5b58\u3001\u5907\u4efd\u6587\u4ef6\u53ca\u914d\u7f6e\u8bb0\u5f55\u3002\u4f5c\u8005\u4e0d\u4fdd\u8bc1\u4e0a\u8ff0\u6570\u636e\u7edd\u5bf9\u65e0\u75d5\u3001\u7edd\u5bf9\u5b89\u5168\u6216\u53ef\u88ab\u5f7b\u5e95\u6e05\u7406\uff1b\u4f60\u5e94\u81ea\u884c\u7ba1\u7406\u548c\u6e05\u7406\u672c\u673a\u6570\u636e\uff0c\u5e76\u59a5\u5584\u4fdd\u7ba1\u8bbe\u5907\u4e0e\u6570\u636e\u3002\u56e0\u8bbe\u5907\u4e22\u5931\u3001\u88ab\u4ed6\u4eba\u8bbf\u95ee\u3001\u7cfb\u7edf\u6545\u969c\u3001\u7b2c\u4e09\u65b9\u8f6f\u4ef6\u6216\u4f60\u81ea\u8eab\u4fdd\u7ba1\u4e0d\u5f53\u5bfc\u81f4\u7684\u4fe1\u606f\u6cc4\u9732\u3001\u6570\u636e\u4e22\u5931\u6216\u8d22\u4ea7\u635f\u5931\uff0c\u4f5c\u8005\u4e0d\u627f\u62c5\u4efb\u4f55\u8d23\u4efb\u3002' },
    { title: '\u7b2c\u4e09\u65b9\u4fee\u6539\u7248\u4e0e\u518d\u5206\u53d1', text: '\u53ea\u6709\u4f5c\u8005\u6b63\u5f0f\u53d1\u5e03\u7684\u7248\u672c\u624d\u4e0e\u672c\u58f0\u660e\u76f8\u5bf9\u5e94\u3002\u4efb\u4f55\u4ece\u975e\u5b98\u65b9\u6e20\u9053\u83b7\u53d6\u3001\u88ab\u4e8c\u6b21\u6253\u5305\u3001\u4fee\u6539\u3001\u6346\u7ed1\u3001\u9644\u52a0\u5176\u4ed6\u7a0b\u5e8f\u6216\u4ee5\u5176\u4ed6\u65b9\u5f0f\u6539\u52a8\u7684\u7248\u672c\uff0c\u5747\u4e0e\u4f5c\u8005\u65e0\u5173\uff1b\u7531\u6b64\u4ea7\u751f\u7684\u529f\u80fd\u5f02\u5e38\u3001\u6570\u636e\u635f\u574f\u3001\u6076\u610f\u7a0b\u5e8f\u3001\u9690\u79c1\u6cc4\u9732\u3001\u8d22\u4ea7\u635f\u5931\u53ca\u6cd5\u5f8b\u8d23\u4efb\uff0c\u4f5c\u8005\u4e0d\u627f\u62c5\u4efb\u4f55\u8d23\u4efb\u3002' },
    { title: '\u81ea\u884c\u4fee\u6539\u3001\u7b2c\u4e09\u65b9\u8f6f\u4ef6\u4e0e\u73af\u5883\u517c\u5bb9', text: '\u4f60\u81ea\u884c\u4fee\u6539\u672c\u5de5\u5177\u914d\u7f6e\u3001\u66ff\u6362\u6587\u4ef6\u3001\u642d\u914d\u4f7f\u7528\u7b2c\u4e09\u65b9\u7a0b\u5e8f\u6240\u4ea7\u751f\u7684\u4efb\u4f55\u540e\u679c\u7531\u4f60\u81ea\u884c\u627f\u62c5\u3002\u4f5c\u8005\u4e0d\u4fdd\u8bc1\u672c\u5de5\u5177\u4e0e\u4f60\u7684\u64cd\u4f5c\u7cfb\u7edf\u3001\u5b89\u5168\u8f6f\u4ef6\u3001\u7f51\u7edc\u73af\u5883\u3001\u786c\u4ef6\u73af\u5883\u6216\u7b2c\u4e09\u65b9\u7a0b\u5e8f\u517c\u5bb9\uff1b\u56e0\u5b89\u5168\u8f6f\u4ef6\u8bef\u62a5\u3001\u7cfb\u7edf\u62e6\u622a\u3001\u6743\u9650\u9650\u5236\u3001\u73af\u5883\u4e0d\u517c\u5bb9\u3001\u8bbe\u5907\u6545\u969c\u7b49\u5bfc\u81f4\u7684\u65e0\u6cd5\u4f7f\u7528\u6216\u635f\u5931\uff0c\u4f5c\u8005\u4e0d\u627f\u62c5\u4efb\u4f55\u8d23\u4efb\uff0c\u4e5f\u4e0d\u627f\u62c5\u9002\u914d\u3001\u4fee\u590d\u6216\u6062\u590d\u4e49\u52a1\u3002' },
    { title: '\u65e0\u552e\u540e\u4e0e\u65e0\u6062\u590d\u4e49\u52a1', text: '\u672c\u5de5\u5177\u6309\u201c\u73b0\u72b6\u201d\u63d0\u4f9b\uff0c\u4f5c\u8005\u6ca1\u6709\u4e49\u52a1\u63d0\u4f9b\u5ba2\u670d\u3001\u6280\u672f\u652f\u6301\u3001\u517c\u5bb9\u6027\u4fee\u590d\u3001\u6570\u636e\u6062\u590d\u3001\u635f\u5931\u8d54\u507f\u6216\u7248\u672c\u66f4\u65b0\u670d\u52a1\uff0c\u4e5f\u4e0d\u4fdd\u8bc1\u4efb\u4f55\u529f\u80fd\u957f\u671f\u53ef\u7528\u6216\u6ee1\u8db3\u4f60\u7684\u7279\u5b9a\u9700\u6c42\u3002' },
    { title: '\u514d\u8d23\u4e0e\u8d23\u4efb\u9650\u5236', text: '\u672c\u5de5\u5177\u6309\u201c\u73b0\u72b6\u201d\u53ca\u201c\u73b0\u6709\u201d\u57fa\u7840\u63d0\u4f9b\uff0c\u4e0d\u4f5c\u4efb\u4f55\u660e\u793a\u6216\u9ed8\u793a\u7684\u4fdd\u8bc1\u3002\u5728\u6cd5\u5f8b\u5141\u8bb8\u7684\u6700\u5927\u8303\u56f4\u5185\uff0c\u4f5c\u8005\u53ca\u4e0e\u672c\u5de5\u5177\u6709\u5173\u7684\u4efb\u4f55\u4eba\u5458\u5747\u4e0d\u5bf9\u56e0\u4e0b\u8f7d\u3001\u5b89\u88c5\u3001\u4f7f\u7528\u6216\u65e0\u6cd5\u4f7f\u7528\u672c\u5de5\u5177\u800c\u4ea7\u751f\u7684\u4efb\u4f55\u76f4\u63a5\u3001\u95f4\u63a5\u3001\u9644\u5e26\u3001\u7279\u6b8a\u3001\u60e9\u7f5a\u6027\u3001\u540e\u679c\u6027\u635f\u5931\u6216\u8d23\u4efb\u8d1f\u8d23\uff0c\u5305\u62ec\u4f46\u4e0d\u9650\u4e8e\u6570\u636e\u4e22\u5931\u3001\u8bbe\u5907\u635f\u574f\u3001\u8d26\u53f7\u5c01\u7981\u3001\u6536\u76ca\u635f\u5931\u3001\u5546\u8a89\u635f\u5931\u3001\u9690\u79c1\u6cc4\u9732\u3001\u7b2c\u4e09\u65b9\u7d22\u8d54\u3001\u6cd5\u5f8b\u7ea0\u7eb7\u53ca\u7ef4\u6743\u8d39\u7528\u3002\u82e5\u4efb\u4f55\u6cd5\u5f8b\u5f3a\u5236\u89c4\u5b9a\u5bfc\u81f4\u672c\u58f0\u660e\u5168\u90e8\u6216\u90e8\u5206\u514d\u8d23\u6761\u6b3e\u65e0\u6cd5\u9002\u7528\uff0c\u4f5c\u8005\u5c31\u672c\u5de5\u5177\u627f\u62c5\u7684\u7d2f\u8ba1\u8d23\u4efb\u4e0a\u9650\u4ee5\u4f60\u4e3a\u4f7f\u7528\u672c\u5de5\u5177\u5b9e\u9645\u652f\u4ed8\u7684\u8d39\u7528\u4e3a\u9650\uff1b\u672c\u5de5\u5177\u5b8c\u5168\u514d\u8d39\uff0c\u6545\u8be5\u4e0a\u9650\u4e3a\u96f6\u5143\u3002' },
    { title: '\u8d23\u4efb\u81ea\u8d1f\u4e0e\u7b2c\u4e09\u65b9\u7d22\u8d54', text: '\u4f60\u81ea\u613f\u627f\u62c5\u4f7f\u7528\u672c\u5de5\u5177\u53ca\u7b2c\u4e09\u65b9\u670d\u52a1\u7684\u5168\u90e8\u98ce\u9669\u4e0e\u5168\u90e8\u8d23\u4efb\u3002\u5982\u56e0\u4f60\u8fdd\u53cd\u6cd5\u5f8b\u6cd5\u89c4\u3001\u7b2c\u4e09\u65b9\u89c4\u5219\u6216\u672c\u58f0\u660e\uff0c\u6216\u56e0\u4f60\u7684\u4f7f\u7528\u884c\u4e3a\u3001\u5bfc\u5165\u5185\u5bb9\u3001\u4fee\u6539\u884c\u4e3a\u5bfc\u81f4\u4efb\u4f55\u7b2c\u4e09\u65b9\u5411\u4f5c\u8005\u63d0\u51fa\u6295\u8bc9\u3001\u7d22\u8d54\u3001\u8bc9\u8bbc\u3001\u4e3e\u62a5\u6216\u5904\u7f5a\uff0c\u7531\u4f60\u8d1f\u8d23\u5904\u7406\u5e76\u627f\u62c5\u5168\u90e8\u8d23\u4efb\u53ca\u8d39\u7528\uff08\u5305\u62ec\u5408\u7406\u7684\u5f8b\u5e08\u8d39\u3001\u8bc9\u8bbc\u8d39\u3001\u4fdd\u5168\u8d39\u53ca\u5dee\u65c5\u8d39\uff09\uff0c\u5e76\u5e94\u4f7f\u4f5c\u8005\u5b8c\u5168\u514d\u8d23\u3002' },
    { title: '\u58f0\u660e\u53d8\u66f4\u4e0e\u6743\u5229\u4fdd\u7559', text: '\u4f5c\u8005\u53ef\u968f\u65f6\u4fee\u6539\u3001\u66f4\u65b0\u3001\u6682\u505c\u6216\u7ec8\u6b62\u672c\u5de5\u5177\u53ca\u672c\u58f0\u660e\u7684\u5168\u90e8\u6216\u90e8\u5206\u5185\u5bb9\uff0c\u65e0\u9700\u53e6\u884c\u901a\u77e5\u3002\u4fee\u6539\u540e\u7684\u58f0\u660e\u81ea\u53d1\u5e03\u6216\u968f\u7248\u672c\u66f4\u65b0\u751f\u6548\uff0c\u4f60\u7ee7\u7eed\u4f7f\u7528\u5373\u89c6\u4e3a\u63a5\u53d7\u4fee\u6539\u5185\u5bb9\u3002\u4f5c\u8005\u672a\u53ca\u65f6\u884c\u4f7f\u6216\u5ef6\u8fdf\u884c\u4f7f\u672c\u58f0\u660e\u9879\u4e0b\u7684\u4efb\u4f55\u6743\u5229\uff0c\u4e0d\u6784\u6210\u5bf9\u8be5\u6743\u5229\u7684\u653e\u5f03\u3002' },
    { title: '\u53ef\u5206\u5272\u6027\u4e0e\u6700\u7ec8\u786e\u8ba4', text: '\u82e5\u672c\u58f0\u660e\u4efb\u4f55\u6761\u6b3e\u88ab\u8ba4\u5b9a\u4e3a\u65e0\u6548\u3001\u4e0d\u5408\u6cd5\u6216\u4e0d\u53ef\u6267\u884c\uff0c\u8be5\u6761\u6b3e\u5e94\u5728\u6cd5\u5f8b\u5141\u8bb8\u7684\u6700\u5c0f\u8303\u56f4\u5185\u8c03\u6574\u6216\u5220\u9664\uff0c\u5176\u4f59\u6761\u6b3e\u4ecd\u7ee7\u7eed\u6709\u6548\u3002\u672c\u58f0\u660e\u4ee5\u4e2d\u6587\u7248\u672c\u4e3a\u51c6\uff0c\u5982\u6709\u4e0d\u4e00\u81f4\uff0c\u4ee5\u4e2d\u6587\u7248\u4e3a\u51c6\u3002\u70b9\u51fb\u201c\u540c\u610f\u5e76\u7ee7\u7eed\u201d\u3001\u8fd0\u884c\u672c\u7a0b\u5e8f\u6216\u4f7f\u7528\u672c\u5de5\u5177\u4efb\u4f55\u529f\u80fd\uff0c\u5373\u8868\u793a\u4f60\u5df2\u5b8c\u6574\u9605\u8bfb\u3001\u7406\u89e3\u5e76\u540c\u610f\u672c\u58f0\u660e\u5168\u90e8\u5185\u5bb9\uff1b\u5982\u4e0d\u540c\u610f\uff0c\u8bf7\u7acb\u5373\u9000\u51fa\u672c\u7a0b\u5e8f\u5e76\u5220\u9664\u672c\u5de5\u5177\u53ca\u5176\u4ea7\u751f\u7684\u76f8\u5173\u6587\u4ef6\u3002' }
  ];

  const DISCLAIMER_SECTIONS_EN = [
    { title: 'Nature of the Tool and Unofficial Status', text: 'This tool is provided free of charge and is intended only for personal learning, technical exchange, and legally owned local or self-built test environments. It has no affiliation, cooperation, authorization, endorsement, or support relationship with any game, platform, service provider, content provider, or their affiliates, does not represent any of them, and must not be construed as having their permission. This disclaimer does not authorize, encourage, or condone any unlawful, non-compliant, or third-party-rule-violating conduct.' },
    { title: 'Free of Charge', text: 'This tool charges no fees and provides no paid version, paid service, or any form of commercial agency. Any demand for payment, transfer, account passwords, or verification codes in the name of this tool is unrelated to the author; please verify carefully and guard against fraud. The author does not authorize any third party to conduct commercial activities or make any commitments in the name of this tool.' },
    { title: 'Lawful Use and Compliance Responsibility', text: 'You undertake to use this tool only for lawful purposes and to ensure that your use complies with the laws and third-party rules applicable to you. The author provides no legal, compliance, or usage advice and does not guarantee the legality, compliance, or availability of this tool in your region or environment; you should verify this before use and bear all compliance responsibility. Minors should read this disclaimer with a guardian and use the tool only with the guardian\'s consent.' },
    { title: 'Data, Credentials, and Disputes Between Users', text: 'All data, files, and credentials that you import, store, share, or use must come from lawful sources and you must have the right to use them. This tool uses local storage and logging measures under its current implementation, but the author does not guarantee the absence of caches, logs, backups, or other local residual data, nor that such data is absolutely secure, cannot be bypassed, corrupted, restored, obtained by third parties, or leaked under any circumstances. Risks and disputes arising from third-party data, files of unknown origin, or third-party services are borne by you and unrelated to the author. Account ownership, recovery, and property disputes between third parties shall be resolved by the parties themselves; the author does not participate and bears no responsibility.' },
    { title: 'Function Behavior and Assumption of Risk', text: 'During operation, this tool may read, back up, modify, or delete local files, load or adjust related components, start local services, modify network requests, API addresses, or launch parameters, and access third-party services and version update addresses. These actions may cause the program to fail to start, crash, corrupt or lose data, cause configuration or network abnormalities, account restriction or bans, device failure, and other direct or indirect losses. Whether and how to use this tool is your own decision; you should back up relevant data and bear all usage risks.' },
    { title: 'Third-Party Services and Force Majeure', text: 'Any third-party services, content, download addresses, and update sources involved in this tool are provided by third parties. The author does not control or guarantee their authenticity, completeness, security, legality, accuracy, continued availability, or freedom from tampering. The author bears no responsibility for inability to use the tool or any losses caused by API changes, service interruptions, network failures, platform restrictions, device failures, force majeure, or other causes beyond the author\'s control, and does not promise recovery, refunds, or compensation.' },
    { title: 'Intellectual Property', text: 'Rights to relevant names, icons, materials, and content belong to their respective owners. This tool does not provide content that infringes the lawful rights of others and does not encourage any infringement or improper use. If a rights holder believes relevant materials infringe their lawful rights, they may contact the author for handling.' },
    { title: 'Privacy and Local Data', text: 'This tool may generate logs, caches, backup files, and configuration records on this computer. The author does not guarantee that such data is absolutely traceless, absolutely secure, or can be completely cleaned; you should manage and clean local data yourself and properly safeguard your device and data. The author bears no responsibility for information leaks, data loss, or property loss caused by device loss, access by others, system failures, third-party software, or your own improper safekeeping.' },
    { title: 'Modified Versions and Redistribution', text: 'Only versions officially released by the author correspond to this disclaimer. Any version obtained from unofficial channels, repackaged, modified, bundled, attached with other programs, or otherwise altered is unrelated to the author; the author bears no responsibility for functional abnormalities, data corruption, malicious programs, privacy leaks, property loss, or legal liability arising from such versions.' },
    { title: 'Self-Modification, Third-Party Software, and Compatibility', text: 'You bear all consequences of modifying this tool\'s configuration, replacing files, or using it with third-party programs. The author does not guarantee compatibility with your operating system, security software, network environment, hardware environment, or third-party programs; the author bears no responsibility for inability to use the tool or losses caused by security software false positives, system blocking, permission restrictions, environment incompatibility, device failures, etc., and has no obligation to adapt, repair, or restore.' },
    { title: 'No After-Sales Service and No Recovery Obligation', text: 'This tool is provided "as is", and the author has no obligation to provide customer service, technical support, compatibility fixes, data recovery, compensation for losses, or version update services, nor does the author guarantee that any function remains available long-term or meets your specific needs.' },
    { title: 'Disclaimer and Limitation of Liability', text: 'This tool is provided on an "as is" and "as available" basis without any express or implied warranty. To the maximum extent permitted by law, the author and any persons related to this tool are not liable for any direct, indirect, incidental, special, punitive, or consequential loss or liability arising from downloading, installing, using, or being unable to use this tool, including but not limited to data loss, device damage, account bans, loss of profits, loss of goodwill, privacy leaks, third-party claims, legal disputes, and enforcement costs. If any mandatory law makes all or part of the disclaimer inapplicable, the author\'s aggregate liability for this tool is limited to the amount you actually paid to use it; this tool is completely free, so that cap is zero.' },
    { title: 'Self-Responsibility and Third-Party Claims', text: 'You voluntarily assume all risks and all responsibility for using this tool and third-party services. If any third party files a complaint, claim, lawsuit, report, or penalty against the author due to your violation of laws, third-party rules, or this disclaimer, or due to your use, imported content, or modifications, you shall handle it and bear all responsibility and costs (including reasonable attorney fees, litigation fees, preservation fees, and travel expenses), and shall fully indemnify the author.' },
    { title: 'Changes to the Disclaimer and Rights Reserved', text: 'The author may modify, update, suspend, or terminate all or part of this tool and this disclaimer at any time without notice. Modified terms take effect upon publication or release with a version update, and your continued use constitutes acceptance. Any failure or delay by the author in exercising any right under this disclaimer does not constitute a waiver of that right.' },
    { title: 'Severability and Final Confirmation', text: 'If any provision of this disclaimer is held invalid, unlawful, or unenforceable, it shall be adjusted or deleted to the minimum extent permitted by law, and the remaining provisions remain effective. The Chinese version of this disclaimer shall prevail in case of inconsistency. Clicking "Agree and Continue", running this program, or using any function of this tool means that you have fully read, understood, and agreed to all terms of this disclaimer; if you disagree, please immediately exit this program and delete this tool and related files it generated.' }
  ];

  function disclaimerSectionsHtml() {
    const list = ui.lang === 'en' ? DISCLAIMER_SECTIONS_EN : DISCLAIMER_SECTIONS;
    let html = '';
    list.forEach(function (sec, i) {
      const no = (i < 9 ? '0' : '') + (i + 1);
      html += '<div class="disc-sec"><div class="disc-sec-head"><span class="disc-sec-no">' + no + '</span><span class="disc-sec-title">' + esc(sec.title) + '</span></div><div class="disc-sec-text">' + esc(sec.text) + '</div></div>';
    });
    return html;
  }

  function disclaimerBodyHtml(isFirst) {
    const badges =
      '<div class="disc-badges">' +
        '<span class="disc-pill primary"><i data-lucide="shield-check"></i>' + L('\u975e\u5b98\u65b9 \u00b7 \u514d\u8d39', 'Unofficial \u00b7 Free') + '</span>' +
        '<span class="disc-pill"><i data-lucide="circle-check"></i>' + L('\u7b2c\u4e09\u65b9\u8f85\u52a9\u5de5\u5177', 'Third-party helper tool') + '</span>' +
        (isFirst ? '<span class="disclaimer-head-pill">' + L('\u9996\u6b21\u542f\u52a8\u5fc5\u8bfb', 'Required on first launch') + '</span>' : '') +
      '</div>';
    const intro =
      '<div class="disc-intro">' +
        badges +
        '<div class="disc-intro-title">' + L('\u7279\u522b\u63d0\u793a', 'Important Notice') + '</div>' +
        '<div class="disc-intro-sub">' + L('\u672c\u7a0b\u5e8f\uff08\u540d\u79f0\uff1aAshby\uff0c\u4ee5\u4e0b\u7b80\u79f0\u201c\u672c\u5de5\u5177\u201d\uff09\u4e3a\u975e\u5b98\u65b9\u7b2c\u4e09\u65b9\u8f85\u52a9\u7a0b\u5e8f\u3002\u4f7f\u7528\u524d\u8bf7\u5b8c\u6574\u9605\u8bfb\u672c\u58f0\u660e\uff1b\u4e00\u65e6\u4e0b\u8f7d\u3001\u8fd0\u884c\u3001\u5bfc\u5165\u6570\u636e\u6216\u8c03\u7528\u672c\u5de5\u5177\u7684\u4efb\u4f55\u529f\u80fd\uff0c\u5373\u89c6\u4e3a\u4f60\u5df2\u9605\u8bfb\u3001\u7406\u89e3\u5e76\u4e0d\u53ef\u64a4\u9500\u5730\u540c\u610f\u672c\u58f0\u660e\u5168\u90e8\u5185\u5bb9\u3002\u5982\u4e0d\u540c\u610f\u4efb\u4f55\u4e00\u6761\uff0c\u8bf7\u7acb\u5373\u505c\u6b62\u4f7f\u7528\u5e76\u5220\u9664\u672c\u5de5\u5177\u3002', 'This program (named Ashby, hereinafter "this tool") is an unofficial third-party helper program. Please read this disclaimer completely before use; downloading, running, importing data, or using any function of this tool means that you have read, understood, and irrevocably agreed to all of its terms. If you disagree with any provision, stop using the tool immediately and delete it.') + '</div>' +
      '</div>';
    const scroll = '<div class="disc-scroll">' + disclaimerSectionsHtml() + '</div>';
    const agree = isFirst
      ? '<div class="disclaimer-agree">' +
          '<div class="disclaimer-check locked" id="disclaimerCheck" role="checkbox" aria-checked="false" aria-disabled="true" tabindex="-1">' +
            '<span class="checkbox" id="disclaimerCheckbox"><i data-lucide="check"></i></span>' +
            '<span class="disclaimer-check-text">' + L('\u6211\u5df2\u9605\u8bfb\u5e76\u540c\u610f\u4ee5\u4e0a\u514d\u8d23\u58f0\u660e', 'I have read and agree to the disclaimer above') + '</span>' +
          '</div>' +
          '<div class="disclaimer-countdown" id="disclaimerCountdown"><i data-lucide="timer"></i><span id="disclaimerCountdownText">' + L('\u8bf7\u4ed4\u7ec6\u9605\u8bfb\u4e0a\u8ff0\u5185\u5bb9\uff0c\u5012\u8ba1\u65f6 ' + DISCLAIMER_COUNTDOWN_SECONDS + ' \u79d2\u540e\u53ef\u9009\u62e9', 'Please read the content above carefully. You may choose after the ' + DISCLAIMER_COUNTDOWN_SECONDS + '-second countdown.') + '</span></div>' +
        '</div>'
      : '';
    return '<div class="confirm-card">' + intro + scroll + agree + '</div>';
  }

  function syncDisclaimerAgree() {
    const btn = $('btnDisclaimerAgree');
    if (!btn) return;
    btn.disabled = !(disclaimerState.countdownLeft <= 0 && disclaimerState.agreed);
  }
  function toggleDisclaimerAgree() {
    if (disclaimerState.countdownLeft > 0) return;
    disclaimerState.agreed = !disclaimerState.agreed;
    const check = $('disclaimerCheck');
    const box = $('disclaimerCheckbox');
    if (check) check.setAttribute('aria-checked', disclaimerState.agreed ? 'true' : 'false');
    if (box) box.classList.toggle('on', disclaimerState.agreed);
    syncDisclaimerAgree();
  }
  function tickDisclaimerCountdown() {
    if (disclaimerState.mode !== 'first') { stopDisclaimerTimer(); return; }
    disclaimerState.countdownLeft -= 1;
    const txt = $('disclaimerCountdownText');
    const bar = $('disclaimerCountdown');
    if (disclaimerState.countdownLeft > 0) {
      if (txt) txt.textContent = L('\u8bf7\u4ed4\u7ec6\u9605\u8bfb\u4e0a\u8ff0\u5185\u5bb9\uff0c\u5012\u8ba1\u65f6 ' + disclaimerState.countdownLeft + ' \u79d2\u540e\u53ef\u9009\u62e9', 'Please read the content above carefully. You may choose after the ' + disclaimerState.countdownLeft + '-second countdown.');
      return;
    }
    stopDisclaimerTimer();
    if (txt) txt.textContent = L('\u5012\u8ba1\u65f6\u7ed3\u675f\uff0c\u8bf7\u9009\u62e9\u300c\u540c\u610f\u300d\u6216\u300c\u4e0d\u540c\u610f\u300d', 'Countdown finished. Choose Agree or Decline.');
    if (bar) bar.classList.add('ready');
    const check = $('disclaimerCheck');
    if (check) {
      check.classList.remove('locked');
      check.setAttribute('aria-disabled', 'false');
      check.setAttribute('tabindex', '0');
    }
    syncDisclaimerAgree();
  }
  function acceptFirstDisclaimer() {
    if (disclaimerState.countdownLeft > 0) { showToast(L('\u8bf7\u7b49\u5f85\u5012\u8ba1\u65f6\u7ed3\u675f\u540e\u518d\u9009\u62e9', 'Please wait for the countdown to finish')); return; }
    if (!disclaimerState.agreed) { showToast(L('\u8bf7\u5148\u52fe\u9009\u300c\u6211\u5df2\u9605\u8bfb\u5e76\u540c\u610f\u4ee5\u4e0a\u514d\u8d23\u58f0\u660e\u300d', 'Please check "I have read and agree to the disclaimer above" first')); return; }
    const btn = $('btnDisclaimerAgree');
    if (btn) btn.disabled = true;
    api('disclaimer.accept').then(function () {
      if (state.data) state.data.disclaimerAccepted = true;
      closeModal(true);
      showToast(L('\u5df2\u540c\u610f\u514d\u8d23\u58f0\u660e', 'Disclaimer accepted'));
      setTimeout(function () { checkUpdate(true); }, 700);
    }).catch(function (e) {
      if (btn) btn.disabled = false;
      showToast(localizeHostMessage(e.message) || L('\u4fdd\u5b58\u5931\u8d25\uff0c\u8bf7\u91cd\u8bd5', 'Save failed. Please try again.'));
    });
  }
  function openDisclaimer(mode) {
    stopDisclaimerTimer();
    disclaimerState.mode = mode;
    disclaimerState.agreed = false;
    disclaimerState.agreedTried = false;
    disclaimerState.countdownLeft = mode === 'first' ? DISCLAIMER_COUNTDOWN_SECONDS : 0;
    if (mode === 'first') {
      openModal({
        icon: 'shield-check',
        title: L('Ashby \u514d\u8d23\u58f0\u660e', 'Ashby Disclaimer'),
        panelClass: 'wide disclaimer-first',
        showClose: false,
        dismissible: false,
        bodyHtml: disclaimerBodyHtml(true),
        buttons: [
          { label: L('\u4e0d\u540c\u610f', 'Decline'), cls: 'btn btn-outline btn-sm', icon: 'x', onclick: function () { api('app.exit').catch(function () {}); } },
          { label: L('\u540c\u610f\u5e76\u7ee7\u7eed', 'Agree and Continue'), id: 'btnDisclaimerAgree', cls: 'btn btn-primary btn-sm', icon: 'shield-check', disabled: true, onclick: acceptFirstDisclaimer }
        ]
      });
      const check = $('disclaimerCheck');
      if (check) {
        check.addEventListener('click', function () {
          if (disclaimerState.countdownLeft > 0) { showToast(L('\u8bf7\u5148\u4ed4\u7ec6\u9605\u8bfb\u514d\u8d23\u58f0\u660e\uff0c\u5012\u8ba1\u65f6\u7ed3\u675f\u540e\u518d\u52fe\u9009', 'Please read the disclaimer first; you may check the box after the countdown.')); return; }
          toggleDisclaimerAgree();
        });
        check.addEventListener('keydown', function (e) {
          if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); check.click(); }
        });
      }
      syncDisclaimerAgree();
      disclaimerState.timer = setInterval(tickDisclaimerCountdown, 1000);
    } else {
      openModal({
        icon: 'shield-check',
        title: L('Ashby \u514d\u8d23\u58f0\u660e', 'Ashby Disclaimer'),
        panelClass: 'wide',
        showClose: true,
        bodyHtml: disclaimerBodyHtml(false),
        buttons: [{ label: L('\u5173\u95ed', 'Close'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: function () { closeModal(true); } }]
      });
    }
  }
  if (btnDisclaimer) {
    btnDisclaimer.addEventListener('click', function () { openDisclaimer('review'); });
  }

  function applyImport() {
    if (state.busy) return;
    closeModal();
    state.busy = true; updateBusy();
    api('import.apply').then(function (d) {
      state.busy = false;
      cloudDirty = false;
      render(d);
      showToast(L('\u672c\u5730\u8d26\u53f7\u5df2\u5bfc\u5165\u8d26\u53f7\u6c60', 'Local accounts imported into the account pool'));
    }).catch(function (e) {
      state.busy = false; updateBusy();
      showToast(localizeHostMessage(e.message) || L('\u5bfc\u5165\u5931\u8d25', 'Import failed'));
    });
  }

  function previewActionText(action) {
    if (action === '\u65b0\u589e\u8d26\u53f7') return L('\u65b0\u589e\u8d26\u53f7', 'New account');
    if (action === '\u66f4\u65b0\u8d26\u53f7') return L('\u66f4\u65b0\u8d26\u53f7', 'Update account');
    return action || L('\u65b0\u589e\u8d26\u53f7', 'New account');
  }

  function showImportPreview(preview) {
    const items = preview.items || [];
    let body = '<div class="modal-lead">' + L(
      '\u5171\u89e3\u6790 ' + items.length + ' \u6761\uff1a\u53ef\u5bfc\u5165 ' + (preview.validCount || 0) + ' \u6761' + ((preview.invalidCount || 0) > 0 ? '\uff0c\u65e0\u6548\u6216\u8df3\u8fc7 ' + preview.invalidCount + ' \u6761' : '') + '\u3002\u786e\u8ba4\u540e\u4f1a\u5199\u5165\u672c\u5730\u5bfc\u5165\u8d26\u53f7\u6c60\u3002',
      'Parsed ' + items.length + ' item' + (items.length === 1 ? '' : 's') + ': ' + (preview.validCount || 0) + ' can be imported' + ((preview.invalidCount || 0) > 0 ? ', ' + preview.invalidCount + ' invalid or skipped' : '') + '. Confirmed items will be written to the local imported account pool.'
    ) + '</div>';
    let rows = '';
    items.forEach(function (it) {
      if (it.valid) {
        let badges = '<span class="badge badge-green">' + esc(previewActionText(it.action)) + '</span>';
        if (it.newer === false) badges += ' <span class="badge badge-amber">' + L('\u5230\u671f\u65f6\u95f4\u4e0d\u665a\u4e8e\u5f53\u524d', 'Expires no later than current') + '</span>';
        rows +=
          '<div class="preview-row">' +
            '<div>' +
              '<div class="preview-name">' + esc(accountName(it.name)) + ' ' + badges + '</div>' +
              '<div class="preview-meta">' + L('\u8d26\u53f7 ', 'Account ') + esc(it.subMasked) + ' \u00b7 ' + L('\u5230\u671f ', 'Expires ') + esc(it.expiresAt) + ' \u00b7 ' + L('\u6765\u6e90 ', 'Source ') + esc(it.fileName) + '</div>' +
            '</div>' +
            '<span class="badge badge-green">' + L('\u6709\u6548', 'Valid') + '</span>' +
          '</div>';
      } else {
        rows +=
          '<div class="preview-row">' +
            '<div>' +
              '<div class="preview-name">' + esc(it.fileName || L('\u6587\u4ef6', 'File')) + ' <span class="badge badge-red">' + L('\u672a\u5bfc\u5165', 'Not imported') + '</span></div>' +
              '<div class="preview-meta preview-error">' + esc(localizeHostMessage(it.error) || L('\u683c\u5f0f\u65e0\u6548', 'Invalid format')) + '</div>' +
            '</div>' +
          '</div>';
      }
    });
    body += '<div class="confirm-card">' + (rows || '<div class="preview-meta">' + L('\u6ca1\u6709\u53ef\u5bfc\u5165\u7684\u5185\u5bb9', 'Nothing to import') + '</div>') + '</div>';
    const buttons = [];
    if ((preview.validCount || 0) > 0) {
      buttons.push({ label: L('\u53d6\u6d88', 'Cancel'), cls: 'btn btn-outline btn-sm', onclick: closeModal });
      buttons.push({ label: L('\u786e\u8ba4\u5bfc\u5165', 'Import'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: applyImport });
    } else {
      buttons.push({ label: L('\u786e\u5b9a', 'OK'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: closeModal });
    }
    openModal({ icon: 'file-json', title: L('\u5bfc\u5165\u8d26\u53f7\u9884\u89c8', 'Import Account Preview'), showClose: false, bodyHtml: body, buttons: buttons });
  }

  btnImport.addEventListener('click', function () {
    if (state.busy) return;
    state.busy = true; updateBusy();
    api('import.pick').then(function (preview) {
      state.busy = false; updateBusy();
      if (!preview || preview.cancelled) return;
      showImportPreview(preview);
    }).catch(function (e) {
      state.busy = false; updateBusy();
      showToast(localizeHostMessage(e.message) || L('\u9009\u62e9\u6587\u4ef6\u5931\u8d25', 'Failed to select file'));
    });
  });

  cloudSources.addEventListener('input', function () { cloudDirty = true; updateBusy(); });
  if (cloudShareConsent) cloudShareConsent.addEventListener('change', updateBusy);

  function openCloudHelp() {
    const item = function (titleZh, titleEn, code, textZh, textEn) {
      return '<div class="help-item"><div class="help-item-title">' + L(titleZh, titleEn) + '</div><code class="help-code">' + code + '</code><p>' + L(textZh, textEn) + '</p></div>';
    };
    const body =
      '<div class="confirm-card">' +
        '<div class="help-intro">' + L('\u4e91\u7aef\u6e05\u5355\u7528\u4e8e\u83b7\u53d6\u8d26\u53f7\u51ed\u636e\u3002\u9ed8\u8ba4\u4f7f\u7528<b>\u5185\u7f6e\u516c\u5f00\u4e91\u7aef\u6e05\u5355</b>\uff0c\u5df2\u5185\u7f6e\u591a\u4e2a\u56fd\u5185 GitHub \u955c\u50cf\u5e76\u4f18\u5148\u5c1d\u8bd5\uff0c\u5931\u8d25\u65f6\u81ea\u52a8\u56de\u9000 GitHub \u539f\u7ad9\uff1b\u754c\u9762\u4e0d\u663e\u793a\u5177\u4f53\u5730\u5740\u3002\u9700\u8981\u81ea\u5b9a\u4e49\u65f6\uff0c\u5728\u8f93\u5165\u6846\u6309\u4ee5\u4e0b\u683c\u5f0f\u9010\u884c\u586b\u5199\uff08\u6700\u591a 8 \u884c\uff09\u3002\u67d0\u4e00\u884c\u4e3a\u7a7a\u6216\u4ee5 <code>#</code> \u5f00\u5934\u4f1a\u88ab\u5ffd\u7565\uff0c\u4e0b\u8f7d\u5931\u8d25\u65f6\u6309\u4ece\u4e0a\u5230\u4e0b\u987a\u5e8f\u81ea\u52a8\u5c1d\u8bd5\u4e0b\u4e00\u884c\u3002', 'The cloud list fetches account credentials. A <b>built-in public cloud list</b> is used by default: multiple domestic GitHub mirrors are tried first, then the original GitHub address is used as fallback; the addresses are not shown. To customize, enter one source per line in the formats below (up to 8 lines). Blank lines or lines starting with <code>#</code> are ignored; if a download fails, the next line is tried from top to bottom.') + '</div>' +
        item('1. \u76f4\u94fe', '1. Direct link', 'https://.../manifest.json', '\u586b\u5199\u53ef\u76f4\u63a5\u4e0b\u8f7d\u6e05\u5355\u6587\u4ef6\u7684 HTTPS / HTTP \u5730\u5740\uff0c\u4e00\u884c\u4e00\u4e2a\u3002', 'Enter a direct HTTPS / HTTP URL that downloads the manifest file, one per line.') +
        item('2. \u84dd\u594f\u4e91\uff08lanzou\uff09', '2. Lanzou (lanzou)', 'lanzou|\u5206\u4eab\u94fe\u63a5|\u5bc6\u7801|\u6587\u4ef6\u540d', '\u8282\u70b9\u7c7b\u578b\u586b <b>lanzou</b>\uff1b\u5206\u4eab\u94fe\u63a5\u586b\u84dd\u594f\u4e91\u5206\u4eab\u9875\u5730\u5740\uff1b\u5bc6\u7801\u6ca1\u6709\u5c31\u7559\u7a7a\uff1b\u6587\u4ef6\u540d\u586b\u6e05\u5355\u6587\u4ef6\u540d\u3002', 'Type is <b>lanzou</b>; enter the Lanzou share page URL, leave the password empty if none, and enter the manifest file name.') +
        item('3. \u84dd\u594f\u4e91\u65b0\uff08ilanzou\uff09', '3. New Lanzou (ilanzou)', 'ilanzou|\u5206\u4eab\u94fe\u63a5|\u5bc6\u7801|\u6587\u4ef6\u540d', '\u9002\u7528\u4e8e ilanzou.com \u5206\u4eab\u94fe\u63a5\uff1b\u5b57\u6bb5\u542b\u4e49\u4e0e\u84dd\u594f\u4e91\u76f8\u540c\u3002', 'For ilanzou.com share links; the fields mean the same as Lanzou.') +
        item('4. \u98de\u673a\u76d8\uff08feijipan\uff09', '4. Feijipan (feijipan)', 'feijipan|\u5206\u4eab\u94fe\u63a5|\u5bc6\u7801|\u6587\u4ef6\u540d', '\u9002\u7528\u4e8e feijipan.com \u5206\u4eab\u94fe\u63a5\uff1b\u5b57\u6bb5\u542b\u4e49\u4e0e\u84dd\u594f\u4e91\u76f8\u540c\u3002', 'For feijipan.com share links; the fields mean the same as Lanzou.') +
      '</div>';
    openModal({
      icon: 'circle-help',
      title: L('\u4e91\u7aef\u6e05\u5355\u4f7f\u7528\u8bf4\u660e', 'Cloud List Guide'),
      panelClass: 'wide',
      showClose: false,
      dismissible: false,
      bodyHtml: body,
      buttons: [{ label: L('\u786e\u5b9a', 'OK'), cls: 'btn btn-primary btn-sm', icon: 'check', onclick: closeModal }]
    });
  }
  if (btnCloudHelp) btnCloudHelp.addEventListener('click', function () { if (!state.busy) openCloudHelp(); });

  if (btnShareCloud) btnShareCloud.addEventListener('click', function () {
    const d = state.data || {};
    const validAccounts = (d.accounts || []).filter(function (a) { return !a.expired; });
    if (state.busy || cloudDirty || !cloudShareConsent || !cloudShareConsent.checked || !validAccounts.length) return;
    const names = validAccounts.map(function (a) { return accountName(a.name); }).join('\u3001');
    const bodyHtml =
      '<div class="confirm-card">' +
        '<div class="preview-name">' + L('\u5c06\u5206\u4eab ' + validAccounts.length + ' \u4e2a\u672a\u5230\u671f\u8d26\u53f7', 'Sharing ' + validAccounts.length + ' unexpired account' + (validAccounts.length === 1 ? '' : 's')) + ' <span class="badge badge-green">' + L('\u6709\u6548', 'Valid') + '</span></div>' +
        '<div class="confirm-text" style="margin-top:6px;word-break:break-all">' + esc(names) + '</div>' +
      '</div>' +
      '<div class="confirm-card">' +
        '<div class="confirm-text">' + L('\u786e\u8ba4\u540e\uff0c\u672c\u673a\u4f1a\u5c06\u8fd9\u4e9b\u8d26\u53f7\u7684\u767b\u5f55\u51ed\u636e\u9010\u4e2a<b>\u52a0\u5bc6</b>\u540e\u53d1\u9001\u7ed9\u7ba1\u7406\u5458\uff1b\u7ba1\u7406\u5458\u6821\u9a8c\u6709\u6548\u671f\u540e\u518d\u5199\u5165 GitHub \u5171\u4eab\u6c60\u3002<b>\u4e0d\u5206\u4eab\u5df2\u8d2d MOD \u5217\u8868</b>\u3002', 'After confirmation, this device encrypts and sends each credential to the administrator, who verifies expiry before writing to the GitHub shared pool. Owned MOD lists are not shared.') + '</div>' +
      '</div>' +
      '<div class="confirm-card">' +
        '<div class="confirm-text" style="color:var(--warning-fg,var(--destructive,inherit))"><b>' + L('\u98ce\u9669\u63d0\u793a\uff1a', 'Risk notice: ') + '</b>' + L('\u5206\u4eab\u5373\u9ed8\u8ba4\u627f\u62c5\u76f8\u5173\u98ce\u9669\uff0c\u8bf7\u786e\u8ba4\u4ec5\u5206\u4eab\u4f60\u613f\u610f\u516c\u5f00\u4f9b\u5176\u4ed6\u7528\u6237\u4f7f\u7528\u7684\u8d26\u53f7\u3002', 'Sharing is at your own risk. Only share accounts you are willing to make available to other users.') + '</div>' +
      '</div>';
    openModal({
      icon: 'share-2',
      title: L('\u5206\u4eab\u6e05\u5355', 'Share List'),
      panelClass: 'medium',
      showClose: false,
      dismissible: false,
      bodyHtml: bodyHtml,
      buttons: [
        { label: L('\u53d6\u6d88', 'Cancel'), cls: 'btn btn-outline btn-sm', icon: 'x', onclick: closeModal },
        { label: L('\u786e\u8ba4\u5206\u4eab', 'Share'), cls: 'btn btn-primary btn-sm', icon: 'send', onclick: function () {
          closeModal();
          state.busy = true; updateBusy();
          let index = 0, okCount = 0, failCount = 0, lastErr = '';
          function nextOne() {
            if (index >= validAccounts.length) return Promise.resolve();
            const acc = validAccounts[index++];
            return api('account.share', { key: acc.key }).then(function (prep) {
              if (!prep || !prep.ciphertext) throw new Error(L('\u5206\u4eab\u5185\u5bb9\u751f\u6210\u5931\u8d25', 'Failed to prepare the share payload'));
              return fetch('https://api.web3forms.com/submit', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
                body: JSON.stringify({
                  access_key: '439ebb63-1080-49a7-b792-677ba4e2d7c2',
                  subject: 'ASHBY-ACCOUNT-SHARE',
                  from_name: 'Ashby \u8d26\u53f7\u5206\u4eab',
                  message: prep.ciphertext
                }),
                cache: 'no-store'
              }).then(function (resp) {
                return resp.json().catch(function () { return null; }).then(function (json) {
                  if (!resp.ok || !json || json.success !== true) throw new Error(L('\u5206\u4eab\u670d\u52a1\u8fd4\u56de\u5931\u8d25\uff0c\u8bf7\u7a0d\u540e\u91cd\u8bd5', 'The sharing service returned an error'));
                  okCount++;
                });
              });
            }).then(nextOne).catch(function (e) {
              failCount++;
              lastErr = e && e.message ? String(e.message) : '';
              return nextOne();
            });
          }
          nextOne().then(function () {
            state.busy = false; updateBusy();
            if (okCount > 0 && failCount === 0) showToast(L('\u5df2\u52a0\u5bc6\u53d1\u9001 ' + okCount + ' \u4e2a\u8d26\u53f7\uff0c\u7b49\u5f85\u7ba1\u7406\u5458\u6821\u9a8c\u5e76\u5199\u5165\u5171\u4eab\u6c60', 'Encrypted and sent ' + okCount + ' account(s); waiting for administrator verification and shared-pool upload'));
            else if (okCount > 0) showToast(L('\u5df2\u53d1\u9001 ' + okCount + ' \u4e2a\uff0c\u5931\u8d25 ' + failCount + ' \u4e2a\uff0c\u8bf7\u7a0d\u540e\u91cd\u8bd5\u5931\u8d25\u9879', 'Sent ' + okCount + ', failed ' + failCount + '; retry failed items later'));
            else showToast(L('\u5206\u4eab\u5931\u8d25\uff0c\u8bf7\u68c0\u67e5\u7f51\u7edc\u8fde\u63a5\u540e\u91cd\u8bd5', 'Sharing failed. Check the network connection') + (lastErr ? ' (' + lastErr + ')' : ''));
          });
        } }
      ]
    });
  });

  btnSaveCloud.addEventListener('click', function () {
    if (state.busy) return;
    state.busy = true; updateBusy();
    api('cloud.save', { text: cloudSources.value }).then(function (d) {
      state.busy = false; cloudDirty = false; render(d); showToast(L('\u4e91\u7aef\u6e05\u5355\u5730\u5740\u5df2\u4fdd\u5b58', 'Cloud list addresses saved'));
    }).catch(function (e) {
      state.busy = false; updateBusy(); showToast(localizeHostMessage(e.message) || L('\u4fdd\u5b58\u5931\u8d25', 'Save failed'));
    });
  });

  btnRefreshCloud.addEventListener('click', function () {
    if (state.busy) return;
    state.busy = true; state.refreshing = true; updateBusy();
    api('cloud.save', { text: cloudSources.value }).then(function (d1) {
      cloudDirty = false; render(d1);
      return api('cloud.refresh');
    }).then(function (d2) {
      state.busy = false; state.refreshing = false; cloudDirty = false; render(d2);
      showToast((d2 && d2.cloudMessage) ? localizeCloudMessage(d2.cloudMessage) : L('\u4e91\u7aef\u5df2\u5237\u65b0', 'Cloud refreshed'));
    }).catch(function (e) {
      state.busy = false; state.refreshing = false; updateBusy();
      showToast(localizeHostMessage(e.message) || L('\u4e91\u7aef\u5237\u65b0\u5931\u8d25', 'Cloud refresh failed'));
    });
  });

  btnBrowseGame.addEventListener('click', function () {
    if (state.busy) return;
    api('game.browse').then(function (d) {
      if (!d || d.cancelled) return;
      render(d); showToast(L('\u6e38\u620f\u76ee\u5f55\u5df2\u66f4\u65b0', 'Game folder updated'));
    }).catch(function (e) { showToast(localizeHostMessage(e.message) || L('\u9009\u62e9\u6e38\u620f\u76ee\u5f55\u5931\u8d25', 'Failed to select game folder')); });
  });

  btnLaunch.addEventListener('click', function () {
    if (!canLaunch()) return;
    state.busy = true; state.launching = true; updateBusy();
    api('game.launch').then(function (d) {
      state.busy = false; state.launching = false; render(d);
      showToast(L('\u5df2\u542f\u52a8\u6e38\u620f\uff0c\u672c\u5730\u8ba4\u8bc1\u8f6c\u53d1\u8fd0\u884c\u4e2d', 'Game launched; local auth forwarding is running'));
    }).catch(function (e) {
      state.busy = false; state.launching = false; updateBusy();
      showToast(localizeHostMessage(e.message) || L('\u542f\u52a8\u5931\u8d25', 'Launch failed'));
    });
  });

  const btnWinMin = $('btnWinMin');
  const btnWinMax = $('btnWinMax');
  const btnWinClose = $('btnWinClose');
  let lastMaximized = null;

  function updateWindowState(maximized) {
    const isMax = !!maximized;
    if (btnWinMax && lastMaximized !== isMax) {
      lastMaximized = isMax;
      btnWinMax.innerHTML = '<i data-lucide="' + (isMax ? 'copy' : 'square') + '"></i>';
      refreshIcons();
    }
    if (btnWinMax) {
      const label = isMax ? L('\u8fd8\u539f', 'Restore') : L('\u6700\u5927\u5316', 'Maximize');
      btnWinMax.title = label;
      btnWinMax.setAttribute('aria-label', label);
    }
    document.body.classList.toggle('is-maximized', isMax);
  }

  (function bindWindowChrome() {
    const topbarEl = document.querySelector('.topbar');
    function isInteractive(target) {
      return !!(target && target.closest && target.closest('button, a, input, textarea, select, [data-no-drag]'));
    }
    if (topbarEl) {
      topbarEl.addEventListener('mousedown', function (e) {
        if (e.button !== 0 || isInteractive(e.target)) return;
        api('window.drag').catch(function () { });
      });
      topbarEl.addEventListener('dblclick', function (e) {
        if (isInteractive(e.target)) return;
        api('window.toggleMaximize').then(function (d) {
          if (d) updateWindowState(!!d.maximized);
        }).catch(function () { });
      });
    }
    if (btnWinMin) btnWinMin.addEventListener('click', function () {
      api('window.minimize').catch(function () { });
    });
    if (btnWinMax) btnWinMax.addEventListener('click', function () {
      api('window.toggleMaximize').then(function (d) {
        if (d) updateWindowState(!!d.maximized);
      }).catch(function () { });
    });
    if (btnWinClose) btnWinClose.addEventListener('click', function () {
      api('window.close').catch(function () { });
    });
  })();

  if (accountModSearch) {
    accountModSearch.addEventListener('input', renderAllModsSearch);
    accountModSearch.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') { accountModSearch.value = ''; renderAllModsSearch(); }
    });
  }
  if (accountModSearchClear) {
    accountModSearchClear.addEventListener('click', function () {
      if (accountModSearch) { accountModSearch.value = ''; renderAllModsSearch(); accountModSearch.focus(); }
    });
  }

  applyTheme();
  applyI18n();
  if (window.chrome && window.chrome.webview) api('lang.set', { lang: ui.lang }).catch(function () { });
  api('app.state').then(function (d) {
    render(d);
    if (!(d && d.disclaimerAccepted)) openDisclaimer('first');
    else setTimeout(function () { checkUpdate(true); }, 700);
  }).catch(function (e) {
    if (poolSummary) poolSummary.textContent = L('\u8bfb\u53d6\u8d26\u53f7\u6c60\u5931\u8d25', 'Failed to load account pool');
    showToast(localizeHostMessage(e.message) || L('\u521d\u59cb\u5316\u5931\u8d25', 'Initialization failed'));
  });
})();
