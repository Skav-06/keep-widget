// Runs in every Keep page before the page's own scripts. Keep's class names are generated,
// so if Keep ever changes shape, this file is the one to update.
(() => {
  if (window.top !== window || location.hostname !== 'keep.google.com') return;

  const Editor = '.IZ65Hb-n0tgWb.IZ65Hb-QQhtn';
  const NoteHash = /^#(LIST|NOTE)\//;

  // One note filling the window. The rest of the page is hidden, not removed: Keep still needs it.
  const NoteCss = `
    #ognwrapper, .notes-container, .VIpgJd-TUo6Hb-xJ5Hnf.XKSfm-L9AdLc-AHe6Kc { visibility: hidden !important; pointer-events: none !important; }
    .Q0hgme-suEOdc { display: none !important; }
    body { overflow: hidden !important; }
    .VIpgJd-TUo6Hb.XKSfm-L9AdLc {
      left: 0 !important; top: 0 !important; right: 0 !important; bottom: 0 !important;
      width: auto !important; height: auto !important; transform: none !important;
      border-radius: 0 !important; box-shadow: none !important;
    }
    ${Editor} {
      width: 100% !important; height: 100% !important; max-height: none !important;
      border: 0 !important; border-radius: 0 !important; box-shadow: none !important;
    }
    ${Editor} > .IZ65Hb-TBnied {
      height: 100% !important; display: flex !important; flex-direction: column !important;
      border: 0 !important; border-radius: 0 !important;
    }
    ${Editor} .IZ65Hb-s2gQvd {
      flex: 1 1 auto !important; max-height: none !important; height: auto !important;
      scrollbar-width: thin; scrollbar-color: rgba(154, 160, 166, .35) transparent;
    }
    ${Editor} .IZ65Hb-nK2kYb, ${Editor} .IZ65Hb-ma6Yeb-INgbqf, ${Editor} .IZ65Hb-r4nke-haAclf { display: none !important; }
    ${Editor} .MPu53c-H9WeWe-oPu43 { opacity: 0; }
    ${Editor} .MPu53c:hover .MPu53c-H9WeWe-oPu43 { opacity: 1; }
  `;

  // The note list with nothing to click but the notes.
  const PickCss = `
    #ognwrapper, .PvRhvb, .h1U9Be-xhiy4, .IZ65Hb-nK2kYb, .IZ65Hb-NGme3c, .IZ65Hb-ma6Yeb-INgbqf, .Q0hgme-suEOdc { display: none !important; }
    .RfDI4d-bN97Pc { margin-left: 0 !important; }
    html { scrollbar-width: thin; scrollbar-color: rgba(154, 160, 166, .35) transparent; }
  `;

  const sheet = new CSSStyleSheet();
  document.adoptedStyleSheets = [sheet];

  const post = message => chrome.webview.postMessage(message);
  const hashOf = path => path.slice(path.indexOf('#'));

  let note = NoteHash.test(location.hash) ? location.pathname + location.hash : null;
  let sent = '', waited = 0, settled = false;

  function show() {
    sheet.replaceSync(note ? NoteCss : PickCss);
    sent = '';
    waited = 0;
    settled = false;
    if (note && location.hash !== hashOf(note)) location.hash = hashOf(note);
    if (!note && NoteHash.test(location.hash)) location.hash = '#home';
  }

  chrome.webview.addEventListener('message', e => {
    note = e.data.note;
    show();
  });

  // Polled, because Keep moves between notes with pushState, which fires no event.
  setInterval(() => {
    if (note) {
      if (location.hash !== hashOf(note)) location.hash = hashOf(note);
    } else if (NoteHash.test(location.hash)) {
      note = location.pathname + location.hash;
      post({ type: 'picked', note });
      show();
    }
  }, 200);

  // Keep's shortcuts act on whichever note has focus (e archives, # deletes) and Escape closes it.
  // A stray key on a widget should do nothing, so only real typing and pressing a focused control get through.
  addEventListener('keydown', e => {
    const typing = e.target.isContentEditable || e.target.matches?.('input, textarea');
    const pressing = e.key === ' ' || e.key === 'Enter';
    if (e.key === 'Escape' || !(typing || pressing)) e.stopImmediatePropagation();
  }, true);

  setInterval(() => {
    if (!note) return;
    const editor = document.querySelector(Editor);
    if (!editor) {
      // Keep has loaded its notes but won't open this one, so it's gone. Only real cards count here:
      // the "Take a note" bar is the same element and is there long before the notes arrive.
      if (document.querySelector('.gkA7Yd-sKfxWe .IZ65Hb-n0tgWb') && ++waited === 15) post({ type: 'missing' });
      return;
    }
    waited = 0;
    if (!settled) {
      settled = true;
      document.activeElement?.blur(); // Keep focuses the first row, which draws lines around it
    }
    const title = editor.querySelector('.IZ65Hb-r4nke-haAclf [role=textbox]')?.textContent ?? '';
    const color = getComputedStyle(editor.querySelector('.IZ65Hb-TBnied')).backgroundColor;
    if (title + color !== sent) {
      sent = title + color;
      post({ type: 'note', title, color });
    }
  }, 1000);

  show();
  post({ type: 'ready' });
})();
