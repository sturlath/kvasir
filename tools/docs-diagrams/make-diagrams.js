// Draws the flow pictures in docs/images/diagrams as SVG files. No packages needed:
//   node tools/docs-diagrams/make-diagrams.js
// Each picture is a list of boxes, arrows with numbered badges, and a legend that says what each
// number means. Change the lists below and run it again; the SVG files are written over.
'use strict';
const fs = require('fs');
const path = require('path');

const out = path.join(__dirname, '..', '..', 'docs', 'images', 'diagrams');
const font = "'Segoe UI', 'Helvetica Neue', Arial, sans-serif";

const colors = {
  ink: '#1f2933', muted: '#52606d', line: '#3e4c59',
  group: '#f5f7fa', groupLine: '#9aa5b1',
  slate: '#e4e8ee', slateLine: '#52606d',
  orange: '#c4501b', peach: '#fdebdc',
  blue: '#2363c1', sky: '#e4eefb',
  purple: '#7b3fc4', lilac: '#f1e9fb',
  grey: '#7b8794',
};

const esc = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

function text(x, y, s, { size = 13, weight = 400, color = colors.muted, anchor = 'middle', style = '' } = {}) {
  return `<text x="${x}" y="${y}" font-size="${size}" font-weight="${weight}" fill="${color}" text-anchor="${anchor}"${style ? ` font-style="${style}"` : ''}>${esc(s)}</text>`;
}

function group(x, y, w, h, title) {
  return `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="10" fill="${colors.group}" stroke="${colors.groupLine}" stroke-width="1.5"/>`
    + text(x + 16, y + 26, title, { size: 15, weight: 700, color: colors.ink, anchor: 'start' });
}

/** A box: a bold title and lines under it. kind: plain, slate, orange, blue, purple. */
function box(x, y, w, h, title, lines = [], kind = 'plain') {
  const look = {
    plain: ['#ffffff', colors.line],
    slate: [colors.slate, colors.slateLine],
    orange: [colors.peach, colors.orange],
    blue: [colors.sky, colors.blue],
    purple: [colors.lilac, colors.purple],
  }[kind];
  const rows = 1 + lines.length;
  const top = y + h / 2 - ((rows - 1) * 19) / 2 + 5;
  let s = `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="8" fill="${look[0]}" stroke="${look[1]}" stroke-width="2"/>`;
  s += text(x + w / 2, top - 3, title, { size: 16, weight: 700, color: colors.ink });
  lines.forEach((l, i) => { s += text(x + w / 2, top + 19 * (i + 1), l, { size: 13 }); });
  return s;
}

/** An arrow along points, with a numbered badge at a point. dashed: on its way back. */
function arrow(points, color, { dashed = false, badge = null, at = null, label = null, labelAt = null } = {}) {
  const d = points.map((p, i) => `${i ? 'L' : 'M'}${p[0]},${p[1]}`).join(' ');
  let s = `<path d="${d}" fill="none" stroke="${colors[color]}" stroke-width="2.2"${dashed ? ' stroke-dasharray="7 5"' : ''} marker-end="url(#head-${color})"/>`;
  if (label) {
    const [lx, ly, anchor = 'middle'] = labelAt;
    s += text(lx, ly, label, { size: 12.5, color: colors[color], anchor });
  }
  if (badge) {
    const [bx, by] = at;
    s += `<circle cx="${bx}" cy="${by}" r="11" fill="#ffffff" stroke="${colors[color]}" stroke-width="1.8"/>`
      + text(bx, by + 4.5, badge, { size: 12.5, weight: 700, color: colors[color] });
  }
  return s;
}

function legend(x, y, items, color = colors.orange) {
  return items.map(([n, c, words], i) => {
    const cy = y + i * 26;
    return `<circle cx="${x + 11}" cy="${cy}" r="11" fill="#ffffff" stroke="${colors[c] ?? color}" stroke-width="1.8"/>`
      + text(x + 11, cy + 4.5, n, { size: 12.5, weight: 700, color: colors[c] ?? color })
      + text(x + 32, cy + 4.5, words, { size: 13.5, color: colors.ink, anchor: 'start' });
  }).join('');
}

function svg(width, height, title, subtitle, body, description) {
  const heads = ['orange', 'blue', 'purple', 'grey', 'line'].map((c) =>
    `<marker id="head-${c}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0,0 L10,5 L0,10 z" fill="${colors[c]}"/></marker>`).join('');
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}" font-family="${font}" role="img" aria-labelledby="t d">
<title id="t">${esc(title)}</title>
<desc id="d">${esc(description)}</desc>
<defs>${heads}</defs>
<rect width="${width}" height="${height}" fill="#ffffff"/>
${text(24, 38, title, { size: 22, weight: 700, color: colors.ink, anchor: 'start' })}
${text(24, 62, subtitle, { size: 14, anchor: 'start' })}
${body}
</svg>
`;
}

// 1. The round trip: from the requester's Kvasir to the developers and back.
function roundTrip() {
  let b = '';
  b += group(20, 90, 360, 550, "The requester's computer");
  b += group(420, 90, 320, 550, 'Shared through');
  b += group(780, 90, 400, 550, "The developers' computers");

  b += box(50, 140, 300, 210, 'Kvasir', ['Idea · Interview · Gaps', 'Challenge · Export', '', 'only lines the requester accepts'], 'orange');
  b += box(460, 140, 240, 100, 'Confluence page', ['the brief, its Updates,', "and Kvasir's data folded"], 'slate');
  b += box(460, 270, 240, 80, 'Kvasir file', ['feature-kvasir.md'], 'slate');
  b += box(810, 140, 340, 210, 'Kvasir', ['Open the brief: as it is,', 'or go through it again', '', 'Plan · Export'], 'blue');
  b += box(50, 440, 300, 90, "The developers' design", ['kept apart, never in the brief'], 'purple');
  b += box(810, 440, 340, 90, 'Coding agent with EGM', ['concepts_brief.md in, a design out']);
  b += box(460, 520, 240, 90, 'Design page', ["under the brief's page,", 'never read back'], 'slate');

  b += arrow([[350, 175], [458, 175]], 'orange', { badge: '1', at: [405, 175] });
  b += arrow([[350, 295], [458, 295]], 'orange', { badge: '1', at: [405, 295] });
  b += arrow([[700, 175], [808, 175]], 'orange', { badge: '2', at: [755, 175] });
  b += arrow([[700, 295], [808, 295]], 'orange', { badge: '2', at: [755, 295] });
  b += arrow([[810, 215], [702, 215]], 'blue', { dashed: true, badge: '3', at: [755, 215] });
  b += arrow([[810, 330], [702, 330]], 'blue', { dashed: true, badge: '3', at: [755, 330] });
  b += arrow([[460, 215], [352, 215]], 'blue', { dashed: true, badge: '3', at: [405, 215] });
  b += arrow([[460, 330], [352, 330]], 'blue', { dashed: true, badge: '3', at: [405, 330] });
  b += arrow([[300, 350], [300, 395], [980, 395], [980, 438]], 'orange', { badge: '4', at: [760, 395] });
  b += arrow([[810, 485], [352, 485]], 'purple', { dashed: true, badge: '5', at: [760, 485] });
  b += arrow([[200, 530], [200, 565], [458, 565]], 'purple', { badge: '6', at: [330, 565] });
  b += arrow([[120, 440], [120, 352]], 'purple', { dashed: true, badge: '7', at: [120, 395] });

  b += legend(30, 680, [
    ['1', 'orange', 'The requester creates a page from the brief, or makes a Kvasir file.'],
    ['2', 'orange', 'A developer opens the brief from the page or the file.'],
    ['3', 'blue', "The developer's plan comes back on the page or in a file. The brief stays as it was."],
    ['4', 'orange', 'Developers who use EGM get concepts_brief.md.'],
  ]);
  b += legend(640, 680, [
    ['5', 'purple', 'Their design comes back to the requester, as it came.'],
    ['6', 'purple', "The requester can put it on a page under the brief's page."],
    ['7', 'purple', 'Compare it with the brief: questions in the Gaps step.'],
  ]);
  return svg(1200, 790, 'A brief from the idea to the developers, and back',
    'Solid arrows: the brief on its way to the developers. Dashed arrows: what comes back.', b,
    "The requester's Kvasir shares the brief as a Confluence page or a Kvasir file. A developer opens it in their own Kvasir, adds a plan, and the plan comes back the same way. Developers who use EGM get concepts_brief.md; their design comes back to the requester, who keeps it apart from the brief, can put it on a design page, and can compare it with the brief.");
}

// 2. Inside Kvasir: every step suggests, the requester confirms.
function insideKvasir() {
  let b = '';
  const steps = [
    ['Idea', ['your words, or text', 'you bring']],
    ['Interview', ['one question', 'at a time']],
    ['Gaps', ['fresh readers find', "what isn't clear"]],
    ['Challenge', ['critics ask the', 'hard questions']],
    ['Export', ['files, a page,', 'a Kvasir file']],
  ];
  steps.forEach(([t, l], i) => {
    const x = 30 + i * 232;
    b += box(x, 90, 200, 86, `${i + 1}. ${t}`, l, i === 4 ? 'orange' : 'plain');
    if (i < 4) b += arrow([[x + 200, 133], [x + 230, 133]], 'line');
  });

  b += group(20, 210, 830, 330, 'In every step');
  b += box(50, 280, 170, 110, 'Context', ['files, web pages,', "a tool's pages,", 'reference notes'], 'slate');
  b += box(270, 280, 170, 110, 'The AI', ['asks, and', 'suggests lines']);
  b += box(490, 280, 150, 110, 'You', ['accept, edit', 'or reject'], 'orange');
  b += box(690, 280, 140, 110, 'The brief', ['confirmed lines,', 'each with its', 'source']);

  b += arrow([[220, 335], [268, 335]], 'grey', { badge: '1', at: [244, 335] });
  b += arrow([[440, 310], [488, 310]], 'orange', { dashed: true, badge: '2', at: [464, 310] });
  b += arrow([[490, 362], [442, 362]], 'orange', { badge: '3', at: [466, 362] });
  b += arrow([[640, 335], [688, 335]], 'orange', { badge: '4', at: [664, 335] });
  b += arrow([[760, 390], [760, 470], [355, 470], [355, 392]], 'blue', { dashed: true, badge: '5', at: [560, 470] });

  b += group(880, 210, 300, 330, 'What goes out');
  ['brief.md', 'planning-page.md', 'concepts_brief.md (EGM)', 'Kvasir file', 'Confluence page'].forEach((t, i) => {
    b += box(910, 250 + i * 56, 240, 44, t, [], i < 3 ? 'plain' : 'slate');
  });
  b += arrow([[830, 335], [878, 335]], 'orange', { badge: '6', at: [854, 335] });

  b += legend(30, 580, [
    ['1', 'grey', 'The AI reads the context you chose. It is material, never part of the brief by itself.'],
    ['2', 'orange', 'It asks one question and suggests lines from your answers.'],
    ['3', 'orange', 'You answer in your own words, in any language.'],
  ]);
  b += legend(640, 580, [
    ['4', 'orange', 'A line counts only when you accept it.'],
    ['5', 'blue', 'Fresh readers and critics read only the confirmed brief.'],
    ['6', 'orange', 'Everything that goes out is made from the confirmed brief.'],
  ]);
  return svg(1200, 670, 'Inside Kvasir: from an idea to a brief',
    'Kvasir asks and writes down. Only lines you accept reach the brief and what goes out.', b,
    'Five steps: Idea, Interview, Gaps, Challenge, Export. In every step the AI reads the context you chose, asks a question and suggests lines; you accept, edit or reject them; only accepted lines make the brief. Fresh readers and critics read only the confirmed brief. brief.md, planning-page.md, concepts_brief.md, the Kvasir file and the Confluence page are made from it.');
}

// 3. One Confluence page over time: create, update, a teammate's edit, the developer, the design.
function pageLife() {
  let b = '';
  b += box(500, 90, 200, 70, 'A teammate', ['edits the page in Confluence']);
  b += group(400, 200, 400, 390, 'Confluence');
  b += box(440, 250, 320, 140, "The brief's page", ['the brief as text', 'Updates: who, when, what changed', "Kvasir's data, folded at the end"], 'slate');
  b += box(440, 470, 320, 90, 'Design page', ['a note first, then the design as text'], 'slate');
  b += `<path d="M600,390 L600,470" stroke="${colors.groupLine}" stroke-width="2"/>` + text(610, 435, 'a page under it', { size: 12.5, anchor: 'start' });
  b += box(40, 250, 300, 310, "The requester's Kvasir", ['Export:', 'As a Confluence page', '', 'The developers\' design'], 'orange');
  b += box(860, 250, 300, 310, "A developer's Kvasir", ['Open a brief someone shared:', 'As a Confluence page', '', 'Plan · Export'], 'blue');

  b += arrow([[340, 280], [438, 280]], 'orange', { badge: '1', at: [390, 280] });
  b += arrow([[340, 320], [438, 320]], 'orange', { badge: '2', at: [390, 320] });
  b += arrow([[440, 360], [342, 360]], 'grey', { dashed: true, badge: '4', at: [390, 360] });
  b += arrow([[600, 160], [600, 248]], 'grey', { dashed: true, badge: '3', at: [600, 205] });
  b += arrow([[760, 285], [858, 285]], 'orange', { badge: '5', at: [810, 285] });
  b += arrow([[860, 340], [762, 340]], 'blue', { dashed: true, badge: '6', at: [810, 340] });
  b += arrow([[340, 515], [438, 515]], 'purple', { badge: '7', at: [390, 515] });

  b += legend(30, 630, [
    ['1', 'orange', 'Create page: one request, on your press, in your name.'],
    ['2', 'orange', 'Update the page: Kvasir reads it first and writes only if nobody changed it.'],
    ['3', 'grey', 'A teammate edits the page in Confluence.'],
    ['4', 'grey', 'Kvasir sees it, says what replacing would lose, and waits for Replace.'],
  ]);
  b += legend(640, 630, [
    ['5', 'orange', "A developer opens the brief from the page's link."],
    ['6', 'blue', 'Their plan goes on the same page, under a heading of its own.'],
    ['7', 'purple', "The design goes on a page under it. Kvasir never reads it back."],
  ]);
  return svg(1200, 740, 'One Confluence page, from the first press to the design',
    'Nothing is sent before a press. Kvasir only changes a page it created, and only when it holds its own data.', b,
    "The requester's Kvasir creates the brief's page and updates it, reading it first. When a teammate edits the page, Kvasir says so and writes only on Replace. A developer opens the brief from the page and adds a plan to it. The developers' design goes on a page under the brief's page, which Kvasir never reads back.");
}

fs.mkdirSync(out, { recursive: true });
for (const [name, make] of [['round-trip', roundTrip], ['inside-kvasir', insideKvasir], ['confluence-page', pageLife]]) {
  fs.writeFileSync(path.join(out, `${name}.svg`), make());
  console.log(`docs/images/diagrams/${name}.svg`);
}
