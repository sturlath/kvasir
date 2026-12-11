// Draws numbered marks on a Kvasir screen for the pictures in docs/, and says which part of the
// screen to keep. Paste it into the browser's console on a page of the docs demo, then call
// kvShot({...}). It changes nothing but the page on screen, and a reload takes it all away.
//
// kvShot({
//   focus: ['.brief-panel', { text: 'Accept all', sel: 'button' }],  // what the picture shows
//   marks: [{ t: '.turn-question', n: 1 }, { t: { text: 'Find gaps' }, n: 2, at: 'tr' }],
//   pad: 18,                                                       // room around the focus
// })
//
// A target is a CSS selector, an element, or { text, sel, i }: the smallest element matching sel
// (any element when left out) whose text holds text, the i-th of them. A mark may take a list of
// targets and boxes them together. A mark draws a box around its target and
// a numbered circle at one corner: tl (the default), tr, bl or br. It answers with the part to keep,
// in the browser's pixels and as a region for a screenshot tool whose frame is frameWidth wide.
window.kvShot = function (spec) {
  const accent = '#c2410c';
  document.querySelectorAll('.kv-ann').forEach(e => e.remove());

  // No real path or company name in a picture.
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let n; (n = walker.nextNode());) {
    if (/OneDrive|\\Users\\/i.test(n.nodeValue)) {
      n.nodeValue = n.nodeValue.replace(/C:\\Users\\[^\s,]*?\\Documents\\Kvasir/g, 'C:\\Users\\dana\\Documents\\Kvasir');
    }
  }
  document.querySelectorAll('input').forEach(i => {
    if (/OneDrive|\\Users\\/i.test(i.placeholder || '')) i.placeholder = 'C:\\Users\\dana\\Documents\\Kvasir';
  });

  const find = t => {
    if (t instanceof Element) return t;
    if (typeof t === 'string') {
      const e = document.querySelector(t);
      if (!e) throw new Error('nothing matches ' + t);
      return e;
    }
    const all = [...document.querySelectorAll(t.sel || '*')]
      .filter(e => e.offsetParent !== null && (e.innerText || e.value || '').includes(t.text))
      .filter((e, _, list) => !list.some(o => o !== e && e.contains(o)));
    const e = all[t.i || 0];
    if (!e) throw new Error('no element holds ' + t.text);
    return e;
  };
  const union = rects => rects.reduce((u, r) => ({
    left: Math.min(u.left, r.left), top: Math.min(u.top, r.top),
    right: Math.max(u.right, r.right), bottom: Math.max(u.bottom, r.bottom),
  }));

  const pad = spec.pad ?? 18;
  const focus = [].concat(spec.focus).map(find);
  focus[0].scrollIntoView({ block: 'start' });
  const first = union(focus.map(e => e.getBoundingClientRect()));
  window.scrollBy(0, first.top - pad - 24);
  if (spec.scroll) window.scrollBy(0, spec.scroll);

  const rectOf = t => union([].concat(t).map(x => find(x).getBoundingClientRect()));
  const marks = (spec.marks || []).map(m => ({ ...m, r: rectOf(m.t) }));
  const extra = [];
  for (const m of marks) {
    const g = m.gap ?? 5;
    const b = { left: m.r.left - g, top: m.r.top - g, right: m.r.right + g, bottom: m.r.bottom + g };
    if (m.box !== false) {
      const box = document.createElement('div');
      box.className = 'kv-ann';
      Object.assign(box.style, {
        position: 'fixed', left: b.left + 'px', top: b.top + 'px', width: (b.right - b.left) + 'px',
        height: (b.bottom - b.top) + 'px', border: `3px solid ${accent}`, borderRadius: '8px',
        zIndex: 99998, pointerEvents: 'none', boxSizing: 'border-box',
      });
      document.body.appendChild(box);
    }
    const at = m.at || 'tl';
    const cx = at.includes('r') ? b.right : b.left;
    const cy = at.includes('b') ? b.bottom : b.top;
    const dot = document.createElement('div');
    dot.className = 'kv-ann';
    dot.textContent = String(m.n);
    Object.assign(dot.style, {
      position: 'fixed', left: (cx - 15) + 'px', top: (cy - 15) + 'px', width: '30px', height: '30px',
      borderRadius: '50%', background: accent, color: '#fff', border: '2.5px solid #fff',
      boxShadow: '0 1px 4px rgba(0,0,0,.45)', font: '700 16px/25px system-ui, Segoe UI, sans-serif',
      textAlign: 'center', zIndex: 99999, pointerEvents: 'none', boxSizing: 'border-box',
    });
    document.body.appendChild(dot);
    extra.push(b, { left: cx - 17, top: cy - 17, right: cx + 17, bottom: cy + 17 });
  }

  const u = union([...focus.map(e => e.getBoundingClientRect()), ...extra]);
  const crop = {
    x: Math.max(0, Math.floor(u.left - pad)), y: Math.max(0, Math.floor(u.top - pad)),
    right: Math.min(innerWidth, Math.ceil(u.right + pad)), bottom: Math.min(innerHeight, Math.ceil(u.bottom + pad)),
  };
  const k = (spec.frameWidth || 1568) / innerWidth;
  return {
    crop, cut: u.bottom + pad > innerHeight,
    region: [crop.x, crop.y, crop.right, crop.bottom].map(v => Math.round(v * k)),
  };
};
'kvShot ready';
