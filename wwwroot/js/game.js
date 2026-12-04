/**
 * game.js — interface de عبقرينو (Abqarino).
 * Parcours : choix du pseudo → profil (âge, classe, mondes) → tableau de bord → jeu → résultats.
 * Les récompenses (XP, pièces, badges, boutique) sont gérées par rewards.js.
 */
'use strict';

const $ = id => document.getElementById(id);
const t = (k, v) => I18N.t(k, v);
const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const SCREENS = ['screenWelcome', 'screenProfile', 'screenDash', 'loading', 'game'];
const DOMAINS = Array.isArray(window.MMK_DOMAINS) ? window.MMK_DOMAINS : [];
const domainById = id => DOMAINS.find(d => d.id === id);
const domainName = d => d ? (d[I18N.getLang()] || d.fr) : '';
const AGES = [{ age: 6, k: 'age6', ico: '🐣' }, { age: 8, k: 'age8', ico: '🎈' }, { age: 10, k: 'age10', ico: '🚀' }, { age: 12, k: 'age12', ico: '🎓' }];
const gradeToAge = g => (g <= 2 ? 6 : g <= 4 ? 8 : g <= 6 ? 10 : 12);
const CORE_DOMAINS = ['math', 'language', 'reading', 'science'];

// ═══════════════════════════════ Pack scolaire Premium (essai + abonnement, vérifié par le serveur) ═══════════════════════════════
let prem = { status: 'none', daysLeft: 0, active: false, trialDays: 7, price: '', checkoutUrl: '', contact: '' };
const premiumOk = () => !!prem.active;
async function loadPremium() {
  try { const r = await fetch('/Premium/Status'); if (r.ok) prem = await r.json(); } catch {}
  refreshPremiumViews();
}
function refreshPremiumViews() {
  if (state.screen === 'screenProfile') renderProfile();
  else if (state.screen === 'screenDash' && state.tab === 'school') renderDash();
  renderChip && renderChip();
}
async function startTrial() {
  try { const r = await fetch('/Premium/StartTrial', { method: 'POST' }); prem = await r.json(); } catch { toast(t('netErr')); return; }
  if (prem.active) {
    state.draft.school = !!state.draft.grade; AudioService.play('badge'); FX.burst(innerWidth / 2, innerHeight / 2, 60);
    toast(t('trialStarted', { n: prem.daysLeft }));
  }
  refreshPremiumViews();
}
async function redeemCode(code) {
  if (!code.trim()) { toast(t('codeEmpty')); return; }
  try {
    const r = await fetch('/Premium/Redeem', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ code }) });
    const d = await r.json();
    if (d.ok) { prem = d.premium; state.draft.school = !!state.draft.grade; AudioService.play('badge'); FX.burst(innerWidth / 2, innerHeight / 2, 90); toast(t('codeOk')); refreshPremiumViews(); }
    else { AudioService.play('wrong'); toast(t(d.message === 'used' ? 'codeUsed' : d.message === 'tooMany' ? 'codeTooMany' : 'codeInvalid')); }
  } catch { toast(t('netErr')); }
}
function paywallHTML() {
  const pay = prem.checkoutUrl ? `<a class="btn primary" href="${esc(prem.checkoutUrl)}" target="_blank" rel="noopener">${t('subscribe')}${prem.price ? ' · ' + esc(prem.price) : ''}</a>` : (prem.price ? `<b>${esc(prem.price)}</b>` : '');
  return `<div class="paywall"><p>${t('payHow')}</p>${pay}${prem.contact ? `<small>${esc(prem.contact)}</small>` : ''}
    <label class="code-label">${t('haveCode')}</label>
    <div class="code-row"><input id="codeInput" class="code-input" type="text" dir="ltr" maxlength="20" autocomplete="off" placeholder="ABQ-XXXXX-XXXXX"/><button type="button" class="btn small primary" id="codeBtn">${t('activate')}</button></div></div>`;
}
function bindPaywall() {
  const b = $('codeBtn'); if (!b) return;
  b.addEventListener('click', () => redeemCode($('codeInput').value));
  $('codeInput').addEventListener('keydown', e => { if (e.key === 'Enter') redeemCode($('codeInput').value); });
}

const state = {
  lang: 'fr', screen: 'screenWelcome', tab: 'home',
  pseudos: [], pickedPseudo: null,
  draft: { age: null, grade: null, domains: [], school: false },
  // partie en cours
  sessionId: '', total: 0, current: 0, hearts: 3, score: 0, maxScore: 0,
  offerThreshold: 70, offerUnlocked: false, busy: false,
  mazeData: null, currentMission: null, activeMissionCell: null, schoolGame: false
};

// ═══════════════════════════════ Effets visuels (confettis) ═══════════════════════════════
const FX = (() => {
  let cv, c, parts = [], run = false;
  const cols = ['#ffd23f', '#ff5fa8', '#53e0ff', '#4cf2a0', '#9b7bff', '#ff9140'];
  function size() { cv.width = innerWidth; cv.height = innerHeight; }
  function loop() {
    c.clearRect(0, 0, cv.width, cv.height);
    parts = parts.filter(p => p.y < cv.height + 20 && p.life > 0);
    for (const p of parts) {
      p.x += p.vx; p.y += p.vy; p.vy += p.g; p.rot += p.vr; p.life -= 0.006;
      c.save(); c.translate(p.x, p.y); c.rotate(p.rot); c.globalAlpha = Math.min(1, p.life * 2);
      c.fillStyle = p.c; c.fillRect(-p.s / 2, -p.s / 3, p.s, p.s * 0.6); c.restore();
    }
    if (parts.length) requestAnimationFrame(loop); else run = false;
  }
  function add(list) { parts.push(...list); if (!run) { run = true; requestAnimationFrame(loop); } }
  return {
    init() { cv = $('fxCanvas'); c = cv.getContext('2d'); size(); addEventListener('resize', size); },
    burst(x = innerWidth / 2, y = innerHeight / 2, n = 60) {
      if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
      add(Array.from({ length: n }, (_, i) => {
        const a = Math.random() * 6.283, v = 3 + Math.random() * 7;
        return { x, y, vx: Math.cos(a) * v, vy: Math.sin(a) * v - 4, g: 0.22, s: 6 + Math.random() * 7, c: cols[i % cols.length], rot: Math.random() * 6, vr: (Math.random() - .5) * .4, life: 1.2 };
      }));
    },
    rain(n = 90) {
      if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
      add(Array.from({ length: n }, (_, i) => ({ x: Math.random() * innerWidth, y: -20 - Math.random() * 200, vx: (Math.random() - .5) * 2, vy: 2 + Math.random() * 3, g: 0.04, s: 7 + Math.random() * 7, c: cols[i % cols.length], rot: Math.random() * 6, vr: (Math.random() - .5) * .3, life: 2 })));
    }
  };
})();

function toast(msg) {
  const el = $('toast'); el.textContent = msg; el.classList.remove('hidden');
  clearTimeout(toast.t); toast.t = setTimeout(() => el.classList.add('hidden'), 2600);
}

// ═══════════════════════════════ Navigation ═══════════════════════════════
function show(id) {
  state.screen = id;
  SCREENS.forEach(s => $(s)?.classList.add('hidden'));
  $(id)?.classList.remove('hidden');
  if (id !== 'game') { $('resultModal').classList.add('hidden'); MazeRenderer.stop(); }
  AudioService.music(id === 'game' ? 'game' : 'menu');
  renderChip();
  scrollTo({ top: 0 });
}

function renderChip() {
  const p = Rewards.current(), chip = $('playerChip');
  if (!p || state.screen === 'screenWelcome') { chip.classList.add('hidden'); return; }
  chip.classList.remove('hidden');
  chip.innerHTML = `<span class="av">${p.avatar}</span><span class="nm">${esc(p.name)}</span> <b>🪙 ${p.progress.coins}</b>`;
}

function route() {
  const p = Rewards.current();
  if (!p) { openWelcome(); return; }
  if (!p.profile) { openProfile(); return; }
  openDash();
}

// ═══════════════════════════════ Langue ═══════════════════════════════
function setLanguage(l, persist = true) {
  state.lang = l; I18N.setLang(l);
  if (persist) { try { localStorage.setItem('mmk_lang', l); } catch {} }
  document.documentElement.lang = l;
  document.documentElement.dir = l === 'ar' ? 'rtl' : 'ltr';
  document.querySelectorAll('.lang-btn').forEach(b => b.classList.toggle('active', b.dataset.lang === l));
  $('tagline').textContent = t('tagline');
  $('footerText').textContent = t('footer');
  $('teacherLink').textContent = t('teacher');
  $('musicBtn').title = t('music'); $('sfxBtn').title = t('sfx');
  const map = { forestTitle: 'forest', mazeHint: 'mazeHint', legendYou: 'legendYou', legendMission: 'legendMission', legendGoal: 'legendGoal',
    gameEyebrow: 'gameEyebrow', gameTitle: 'gameTitle', quitButton: 'quit', progressLabel: 'progress', agentHelp: 'help', agentRules: 'rules',
    restartButton: 'replay', dashButton: 'toDash', shareButton: 'share', voucherTitle: 'congrats', voucherHint: 'voucherHint' };
  for (const id in map) { const el = $(id); if (el) el.textContent = t(map[id]); }
}

function rerender() {
  const s = state.screen;
  if (s === 'screenWelcome') renderWelcome();
  else if (s === 'screenProfile') renderProfile();
  else if (s === 'screenDash') renderDash();
  renderChip();
}

// ═══════════════════════════════ Écran 1 : pseudo ═══════════════════════════════
function openWelcome() { Rewards.logout(); state.pickedPseudo = null; state.pseudos = Rewards.randomPseudos(state.lang); renderWelcome(); show('screenWelcome'); }

function renderWelcome() {
  $('heroEyebrow').textContent = t('heroEyebrow');
  $('heroTitle').innerHTML = t('heroTitle');          // texte interne, jamais saisi par l'utilisateur
  $('heroSub').textContent = t('heroSub');
  $('mascotSpeech').textContent = t('mascotHi');
  $('pseudoTitle').textContent = t('pseudoTitle');
  $('pseudoSub').textContent = t('pseudoSub');
  $('shuffleBtn').textContent = t('shuffle');
  if (!state.pseudos.length || state.pseudoLang !== state.lang) { state.pseudos = Rewards.randomPseudos(state.lang); state.pseudoLang = state.lang; }
  const grid = $('pseudoGrid');
  grid.innerHTML = state.pseudos.map((p, i) => `
    <button type="button" class="pseudo${state.pickedPseudo === i ? ' selected' : ''}" role="option" data-i="${i}" aria-label="${esc(p.name)}">
      <span class="em">${p.avatar}</span><span>${esc(p.name)}</span>
    </button>`).join('');
  grid.querySelectorAll('.pseudo').forEach(b => b.addEventListener('click', () => pickPseudo(Number(b.dataset.i), b)));

  const players = Rewards.list();
  $('existingBox').classList.toggle('hidden', !players.length);
  $('existingTitle').textContent = t('existing');
  $('existingList').innerHTML = players.map(p => `
    <button type="button" class="chip" data-n="${esc(p.name)}"><span class="av">${p.avatar}</span>${esc(p.name)} <small>${t('level')} ${Rewards.levelOf(p.progress.xp)}</small></button>`).join('');
  $('existingList').querySelectorAll('.chip').forEach(b => b.addEventListener('click', () => {
    AudioService.play('select');
    const p = Rewards.list().find(x => x.name === b.dataset.n);
    if (p) { Rewards.select(p.name, p.avatar); route(); }
  }));
}

function pickPseudo(i, btn) {
  const p = state.pseudos[i]; if (!p) return;
  state.pickedPseudo = i;
  AudioService.play('select'); FX.burst(btn.getBoundingClientRect().left + btn.offsetWidth / 2, btn.getBoundingClientRect().top + 30, 28);
  document.querySelectorAll('.pseudo').forEach(x => x.classList.toggle('selected', x === btn));
  AudioService.speak(t('hello', { name: p.name }), state.lang);
  setTimeout(() => {
    const player = Rewards.select(p.name, p.avatar);
    if (player.profile) openDash(); else openProfile();
  }, 650);
}

// ═══════════════════════════════ Écran 2 : profil ═══════════════════════════════
function openProfile() {
  const p = Rewards.current(); if (!p) { openWelcome(); return; }
  const pr = p.profile || {};
  state.draft = { age: pr.age || null, grade: pr.grade || null, domains: [...(pr.domains || [])], school: !!pr.school };
  renderProfile(); show('screenProfile');
}

function visibleDomains() { return state.draft.school ? DOMAINS.filter(d => Rewards.isSchoolDomain(d.id)) : DOMAINS; }

function renderProfile() {
  const p = Rewards.current(); if (!p) return;
  const d = state.draft, max = Rewards.MAX_DOMAINS, min = Rewards.MIN_DOMAINS;
  $('profAvatar').textContent = p.avatar;
  $('profEyebrow').textContent = t('profEyebrow');
  $('profTitle').textContent = t('profTitle', { name: p.name });
  $('stepAge').textContent = t('stepAge'); $('stepAgeSub').textContent = t('stepAgeSub');
  $('stepGrade').textContent = t('stepGrade'); $('stepGradeSub').textContent = t('stepGradeSub');
  $('stepDomains').textContent = t('stepDomains', { max }); $('stepDomainsSub').textContent = t('stepDomainsSub', { min, max });
  $('profBack').textContent = t('back'); $('saveProfile').textContent = t('saveProfile');

  // Âge
  const ag = $('ageGrid');
  ag.innerHTML = AGES.map(a => `<button type="button" class="age-card${d.age === a.age ? ' selected' : ''}" data-age="${a.age}" aria-pressed="${d.age === a.age}"><span class="ico">${a.ico}</span>${t(a.k)}</button>`).join('');
  ag.querySelectorAll('.age-card').forEach(b => b.addEventListener('click', () => {
    AudioService.play('click'); d.age = Number(b.dataset.age);
    if (d.grade && gradeToAge(d.grade) !== d.age) { d.grade = null; d.school = false; }
    renderProfile();
  }));

  // Classe
  const gr = $('gradeRow'); gr.innerHTML = '';
  const group = (label, from, to) => {
    const box = document.createElement('div'); box.className = 'grade-group';
    box.innerHTML = `<span class="grade-label">${t(label)}</span><div class="grade-chips">${Array.from({ length: to - from + 1 }, (_, i) => {
      const g = from + i; return `<button type="button" class="grade-chip${d.grade === g ? ' selected' : ''}" data-g="${g}" aria-pressed="${d.grade === g}">${t('grade' + g)}</button>`; }).join('')}</div>`;
    gr.appendChild(box);
  };
  group('gradePrimary', 1, 6); group('gradeMiddle', 7, 9);
  gr.querySelectorAll('.grade-chip').forEach(b => b.addEventListener('click', () => {
    AudioService.play('click');
    const g = Number(b.dataset.g);
    d.grade = d.grade === g ? null : g;
    if (d.grade) d.age = gradeToAge(d.grade); else d.school = false;
    renderProfile();
  }));

  renderPremium(); renderDomainPicker(); updateSaveState();
}

function renderPremium() {
  const d = state.draft, box = $('premiumBox'), ok = premiumOk();
  if (!ok) d.school = false;
  box.className = 'premium' + (d.school ? ' on' : '');
  let status = '';
  if (prem.status === 'trial') status = `<div class="prem-status">${t('trialLeft', { n: prem.daysLeft })}</div>`;
  else if (prem.status === 'active') status = `<div class="prem-status ok">${t('activeLeft', { n: prem.daysLeft })}</div>`;
  let action = '';
  if (ok) action = '';
  else if (prem.status === 'expired') action = `<h4 class="prem-expired">🔒 ${t('expiredTitle')}</h4><p>${t('expiredDesc')}</p>${paywallHTML()}`;
  else action = `<button type="button" class="btn primary trial-btn" id="trialBtn" ${d.grade ? '' : 'disabled'}>${t('trialStart', { n: prem.trialDays })}</button>
      <small class="trial-note">${t('trialNote')}</small>${paywallHTML()}`;
  box.innerHTML = `
    <div class="premium-head"><span class="premium-tag">${t('premiumTag')}</span><h3>${t('premiumTitle')}</h3>
      ${ok ? `<button type="button" class="switch${d.school ? ' on' : ''}" id="premiumSwitch" role="switch" aria-checked="${d.school}" aria-label="${t('premiumTitle')}" ${d.grade ? '' : 'disabled'}></button>` : ''}</div>
    <p>${t('premiumDesc')}</p>
    <ul><li>${t('premiumB1')}</li><li>${t('premiumB2')}</li><li>${t('premiumB3')}</li></ul>
    ${status}${action}
    ${d.grade ? '' : `<div class="premium-warn">🔒 ${t('premiumNeedGrade')}</div>`}`;
  const sw = $('premiumSwitch');
  if (sw) sw.addEventListener('click', () => {
    if (!state.draft.grade) return;
    d.school = !d.school; AudioService.play(d.school ? 'badge' : 'unselect');
    if (d.school) { d.domains = d.domains.filter(Rewards.isSchoolDomain); FX.burst(innerWidth / 2, innerHeight / 2, 40); }
    renderProfile();
  });
  const tb = $('trialBtn'); if (tb) tb.addEventListener('click', startTrial);
  bindPaywall();
}

function renderDomainPicker() {
  const d = state.draft, max = Rewards.MAX_DOMAINS, full = d.domains.length >= max;
  const grid = $('domainGrid');
  grid.innerHTML = visibleDomains().map(dm => {
    const sel = d.domains.includes(dm.id);
    const sub = d.school ? Rewards.subjectName(dm.id, state.lang) : '';
    const reco = d.grade && CORE_DOMAINS.includes(dm.id) ? `<span class="reco">⭐ ${t('recommended')}</span>` : '';
    return `<button type="button" class="domain-card${sel ? ' selected' : ''}" data-id="${dm.id}" style="--domain:${esc(dm.color)}" aria-pressed="${sel}" ${(!sel && full) ? 'disabled' : ''}>
      ${reco}<span class="check">✓</span><span class="domain-emoji">${dm.emoji}</span><b class="domain-name">${esc(domainName(dm))}</b>${sub ? `<span class="domain-sub">${esc(sub)}</span>` : ''}</button>`;
  }).join('');
  grid.querySelectorAll('.domain-card').forEach(b => b.addEventListener('click', () => {
    const id = b.dataset.id, i = d.domains.indexOf(id);
    if (i >= 0) { d.domains.splice(i, 1); AudioService.play('unselect'); }
    else if (d.domains.length < max) {
      d.domains.push(id); AudioService.play('select');
      AudioService.speak(domainName(domainById(id)), state.lang);
    }
    renderDomainPicker(); updateSaveState();
  }));
  const badge = $('pickedBadge');
  badge.textContent = t('pickedOf', { n: d.domains.length, max }); badge.classList.toggle('full', full);
  $('domainNote').textContent = full ? '✋ ' + t('maxReached') : (d.school && d.grade ? '📘 ' + t('domainsBySchool', { grade: t('grade' + d.grade) }) : '');
}

function updateSaveState() {
  const d = state.draft, ok = !!d.age && d.domains.length >= Rewards.MIN_DOMAINS;
  $('saveProfile').disabled = !ok;
  $('profileError').textContent = '';
}

// ═══════════════════════════════ Écran 3 : tableau de bord ═══════════════════════════════
function openDash(tab) { if (tab) state.tab = tab; renderDash(); show('screenDash'); }

function renderDash() {
  const p = Rewards.current(); if (!p || !p.profile) return;
  const tabs = [['home', 'tabHome'], ['rewards', 'tabRewards'], ['shop', 'tabShop'], ['school', 'tabSchool']];
  const bar = $('dashTabs');
  bar.innerHTML = tabs.map(([id, k]) => `<button type="button" class="tab${state.tab === id ? ' active' : ''}" role="tab" aria-selected="${state.tab === id}" data-tab="${id}">${t(k)}</button>`).join('');
  bar.querySelectorAll('.tab').forEach(b => b.addEventListener('click', () => { AudioService.play('click'); state.tab = b.dataset.tab; renderDash(); }));
  const body = $('dashBody');
  ({ home: dashHome, rewards: dashRewards, shop: dashShop, school: dashSchool }[state.tab] || dashHome)(p, body);
}

function ageLabel(age) { const a = AGES.find(x => x.age === age); return a ? t(a.k) : ''; }

function dashHome(p, body) {
  const pr = p.progress, prof = p.profile, lvl = Rewards.levelOf(pr.xp), xp = Rewards.xpInLevel(pr.xp);
  const daily = Rewards.dailyState();
  const doms = prof.domains.map(id => domainById(id)).filter(Boolean);
  body.innerHTML = `
  <div class="dash-grid">
    <div class="card player-card">
      <div class="avatar-big">${p.avatar}</div>
      <div style="flex:1;min-width:0">
        <h2>${esc(p.name)}</h2>
        <div class="level-line"><span class="level-pill">${t('level')} ${lvl}</span></div>
        <div class="bar gold"><div style="width:${xp}%"></div></div>
        <div class="xp-text">${t('xpTo', { n: Rewards.XP_PER_LEVEL - xp, lvl: lvl + 1 })}</div>
        <div class="coins">🪙 ${pr.coins} ${t('coins')}</div>
      </div>
    </div>

    <div class="card play-card">
      <h2>${t('welcomeBack', { name: esc(p.name) })}</h2>
      <p class="sub">${t('readyPlay')}</p>
      <div class="chips">
        <span class="tagchip" style="--c:#53e0ff">${ageLabel(prof.age)}</span>
        ${prof.grade ? `<span class="tagchip" style="--c:#4cf2a0">🎒 ${t('grade' + prof.grade)}</span>` : ''}
        ${prof.school && premiumOk() ? `<span class="tagchip prem">👑 ${t('premiumTitle')}</span>` : ''}
        ${doms.map(d => `<span class="tagchip" style="--c:${esc(d.color)}">${d.emoji} ${esc(domainName(d))}</span>`).join('')}
      </div>
      <div class="play-actions">
        <button type="button" id="playBtn" class="btn primary big">${t('play')}</button>
        <button type="button" id="editProfile" class="btn ghost">${t('changeProfile')}</button>
        <button type="button" id="switchPlayer" class="btn ghost">${t('switchPlayer')}</button>
      </div>
    </div>

    <div class="stats full">
      <div class="stat"><span class="ico">⭐</span><b>${pr.stars}</b><span>${t('stars')}</span></div>
      <div class="stat"><span class="ico">🏆</span><b>${pr.wins}</b><span>${t('wins')} · ${pr.games} ${t('games').toLowerCase()}</span></div>
      <div class="stat"><span class="ico">🔥</span><b>${isStreakAlive(pr) ? pr.streak : 0}</b><span>${t('streak')}</span></div>
      <div class="stat"><span class="ico">🎯</span><b>${pr.bestPct}%</b><span>${t('best')}</span></div>
    </div>

    <div class="card daily ${daily.chestReady ? 'ready' : ''}">
      <div class="big">${daily.chestReady ? '🎁' : '📦'}</div>
      <div><h3>${t('dailyChest')}</h3><p>${daily.chestReady ? t('dailyReady') : t('dailyClaimed')}</p>
        ${daily.chestReady ? `<button type="button" id="claimChest" class="btn green">${t('claim')}</button>` : ''}</div>
    </div>

    <div class="card">
      <h3 style="font-size:21px">🎯 ${t('questTitle')}</h3>
      <p class="sub">${t('questText', { n: daily.questTarget })}</p>
      <div class="bar pink" style="margin:12px 0 8px"><div style="width:${Math.min(100, daily.questStars / daily.questTarget * 100)}%"></div></div>
      <div style="display:flex;justify-content:space-between;align-items:center;gap:10px;font-weight:900">
        <span>⭐ ${Math.min(daily.questStars, daily.questTarget)} / ${daily.questTarget}</span>
        ${daily.questDone && !daily.questClaimed ? `<button type="button" id="claimQuest" class="btn green small">${t('questClaim')} +${daily.questReward} 🪙</button>`
          : daily.questClaimed ? `<span style="color:var(--green)">✅ +${daily.questReward} 🪙</span>` : ''}
      </div>
    </div>
    <div id="trustLine" class="full note" style="text-align:center"></div>
  </div>`;

  $('playBtn').addEventListener('click', () => { AudioService.play('select'); startGame(); });
  $('editProfile').addEventListener('click', () => { AudioService.play('click'); openProfile(); });
  $('switchPlayer').addEventListener('click', () => { AudioService.play('click'); openWelcome(); });
  $('claimChest')?.addEventListener('click', e => {
    const n = Rewards.claimChest(); AudioService.play('coin'); const r = e.target.getBoundingClientRect(); FX.burst(r.left + r.width / 2, r.top, 50);
    toast(t('claimed', { n })); renderChip(); renderDash();
  });
  $('claimQuest')?.addEventListener('click', e => {
    const n = Rewards.claimQuest(); AudioService.play('badge'); const r = e.target.getBoundingClientRect(); FX.burst(r.left + r.width / 2, r.top, 50);
    toast(t('questDone', { n })); renderChip(); renderDash();
  });
  renderTrust();
}

function isStreakAlive(pr) {
  if (!pr.lastPlay) return false;
  const n = new Date(), td = new Date(n.getFullYear(), n.getMonth(), n.getDate()), d = new Date(pr.lastPlay + 'T00:00:00');
  return Math.round((td - d) / 86400000) <= 1;
}

function dashRewards(p, body) {
  const pr = p.progress, got = Object.keys(pr.badges).length, L = state.lang;
  const nm = o => o[L] || o.fr, ds = o => o['d' + L] || o.dfr;
  body.innerHTML = `
  <div class="card" style="margin-bottom:18px">
    <div style="display:flex;justify-content:space-between;flex-wrap:wrap;gap:8px;align-items:center;margin-bottom:14px">
      <h2 class="section" style="margin:0">🏅 ${t('badgesTitle')}</h2><span class="count-badge">${t('badgesCount', { n: got, total: Rewards.BADGES.length })}</span></div>
    <div class="badge-grid">${Rewards.BADGES.map(b => `
      <div class="badge${pr.badges[b.id] ? ' got' : ''}" title="${esc(ds(b))}"><span class="ico">${b.e}</span><b>${esc(nm(b))}</b><small>${esc(ds(b))}</small></div>`).join('')}</div>
  </div>
  <div class="dash-grid">
    <div class="card"><h2 class="section">🎟️ ${t('vouchersTitle')}</h2><div class="list">
      ${pr.vouchers.length ? pr.vouchers.map(v => `<div class="row voucher-row"><span>🎁</span><div><code>${esc(v.code)}</code><div class="note" style="margin:0">${t('voucherShow')}</div></div><span class="sp">${esc(v.value)}</span></div>`).join('')
        : `<div class="empty">${t('noVoucher')}</div>`}</div></div>
    <div class="card"><h2 class="section">📜 ${t('historyTitle')}</h2><div class="list">
      ${pr.history.length ? pr.history.map(h => `<div class="row ${h.won ? 'win' : 'lose'}"><span>${h.won ? '🏆' : '💪'}</span><span>${esc(h.date)}${h.school ? ' 🎓' : ''}</span><span class="sp">⭐ ${h.stars}/${h.max}</span></div>`).join('')
        : `<div class="empty">${t('noHistory')}</div>`}</div></div>
  </div>`;
}

function dashShop(p, body) {
  const pr = p.progress, L = state.lang;
  body.innerHTML = `
  <div class="card">
    <div style="display:flex;justify-content:space-between;flex-wrap:wrap;gap:8px;align-items:center">
      <div><h2 class="section" style="margin:0">🛍️ ${t('shopTitle')}</h2><p class="sub">${t('shopSub')}</p></div>
      <span class="coins" style="margin:0;font-size:20px">🪙 ${pr.coins}</span></div>
    <div class="shop-grid" style="margin-top:18px">${Rewards.SKINS.map(s => {
      const own = pr.skins.includes(s.id), eq = pr.skin === s.id;
      return `<div class="skin${eq ? ' eq' : ''}"><span class="ico">${s.e}</span><b>${esc(s[L] || s.fr)}</b>
        ${eq ? `<span class="tagchip" style="--c:#4cf2a0">${t('equipped')}</span>`
          : own ? `<button type="button" class="btn small" data-equip="${s.id}">${t('equip')}</button>`
          : `<span class="price">🪙 ${s.cost}</span><button type="button" class="btn small primary" data-buy="${s.id}" ${pr.coins < s.cost ? 'disabled title="' + esc(t('notEnough')) + '"' : ''}>${t('buy')}</button>`}</div>`;
    }).join('')}</div>
  </div>`;
  body.querySelectorAll('[data-buy]').forEach(b => b.addEventListener('click', () => {
    const r = Rewards.buySkin(b.dataset.buy);
    if (r.ok) { AudioService.play('badge'); FX.burst(innerWidth / 2, innerHeight / 2, 70); toast('🎉 ' + t('boughtMsg')); renderChip(); renderDash(); }
    else { AudioService.play('wrong'); toast(t('notEnough')); }
  }));
  body.querySelectorAll('[data-equip]').forEach(b => b.addEventListener('click', () => { Rewards.equipSkin(b.dataset.equip); AudioService.play('select'); renderDash(); }));
}

function dashSchool(p, body) {
  const prof = p.profile, pr = p.progress;
  if (!prof.school || !premiumOk()) {
    body.innerHTML = `<div class="card lock-card"><div class="big">👑</div><h2 class="section">${t(prem.status === 'expired' ? 'expiredTitle' : 'premiumTitle')}</h2><p class="sub" style="margin-bottom:16px">${t(prem.status === 'expired' ? 'expiredDesc' : 'schoolLocked')}</p>
      <button type="button" class="btn primary" id="goPremium">${t(prem.status === 'expired' ? 'subscribe' : 'schoolGoPremium')}</button></div>`;
    $('goPremium').addEventListener('click', () => { AudioService.play('select'); openProfile(); });
    return;
  }
  const ids = [...new Set([...prof.domains, ...Object.keys(pr.domainStars)])].filter(Rewards.isSchoolDomain);
  const rows = ids.map(id => {
    const s = pr.domainStars[id] || 0, m = pr.domainMax[id] || 0, pct = m ? Math.round(s / m * 100) : 0, sub = Rewards.SUBJECTS[id];
    return `<div class="subject"><span class="ico">${sub.e}</span><div><b>${esc(Rewards.subjectName(id, state.lang))}</b><div class="bar"><div style="width:${pct}%"></div></div></div><span class="pct">${m ? pct + '%' : '–'}</span></div>`;
  }).join('');
  body.innerHTML = `<div class="card"><div style="display:flex;gap:10px;align-items:center;flex-wrap:wrap"><span class="premium-tag">${t('premiumTag')}</span>
    <h2 class="section" style="margin:0">🎒 ${t('schoolTitle')}${prof.grade ? ' · ' + t('grade' + prof.grade) : ''}</h2></div>
    <p class="sub" style="margin-bottom:16px">${t('schoolSub')}</p>
    <div class="list">${rows || `<div class="empty">${t('schoolNoData')}</div>`}</div></div>`;
}

// ── Badge de confiance (questions validées par des enseignants) ──
let contentStats = null;
async function loadContentStats() { try { contentStats = await (await fetch('/Content/Stats')).json(); } catch { contentStats = null; } renderTrust(); }
function renderTrust() {
  const el = $('trustLine'); if (!el) return;
  const s = contentStats && contentStats[state.lang];
  if (!s || !s.validated || !s.total) { el.textContent = ''; return; }
  el.textContent = t('trustBadge', { n: s.validated, pct: Math.max(1, Math.round(s.validated / s.total * 100)) });
}

// ═══════════════════════════════ Démarrage de la partie ═══════════════════════════════
async function startGame() {
  const p = Rewards.current(); if (!p || !p.profile) return;
  const prof = p.profile;
  if (prof.school && !premiumOk()) { toast(t('premiumRequired')); openProfile(); return; }   // essai terminé ou pas encore activé
  show('loading'); animateLoadBar();
  state.busy = false; state.schoolGame = !!prof.school;
  try {
    const r = await fetch('/Home/Start', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ playerName: p.name, age: prof.age, grade: prof.grade, schoolPack: !!prof.school, language: state.lang, domains: prof.domains, onboardingAnswers: [] })
    });
    const data = await r.json();
    if (r.status === 402) { await loadPremium(); toast(t('premiumRequired')); openProfile(); return; }
    if (!r.ok) { show('screenDash'); toast(data.message || t('err')); return; }
    Object.assign(state, {
      sessionId: data.sessionId, total: data.total, current: 0, hearts: 3, score: 0, maxScore: data.total * 3,
      mazeData: data.maze, currentMission: data.firstMission || null, activeMissionCell: null, offerUnlocked: false
    });
    if (data.offer) { state.offerThreshold = data.offer.thresholdPercent; $('offerPill').classList.remove('hidden'); updateOfferBar(0, false); }
    setTimeout(() => {
      show('game');
      $('missionContent').innerHTML = `<div class="mission-placeholder"><span>🎯</span><h3>${t('firstMission')}</h3><p>${t('getReady')}</p></div>`;
      MazeRenderer.setSkin(Rewards.skinEmoji());
      if (data.maze && data.maze.size) MazeRenderer.load(data.maze, data.maze.startCell || 0);
      updateHud(); setBuddyMessage(t('startMsg'));
      AudioService.play('whoosh');
      $('mazeCanvas').focus({ preventScroll: true });
    }, 1300);
  } catch { show('screenDash'); toast(t('netErr')); }
}

function animateLoadBar() {
  const list = t('loading'); let pct = 0;
  const bar = $('loadBar'), msg = $('loadingMsg'); bar.style.width = '0';
  msg.textContent = list[0];
  const iv = setInterval(() => {
    pct = Math.min(pct + 25, 100); bar.style.width = pct + '%';
    msg.textContent = list[Math.min(list.length - 1, Math.floor(pct / 25) - 1)] || list[0];
    if (pct >= 100) clearInterval(iv);
  }, 320);
}

// ═══════════════════════════════ Missions ═══════════════════════════════
function renderMission(m) {
  if (!m) return;
  const box = $('missionContent'), young = (Rewards.current()?.profile?.age || 8) <= 9;
  const domain = domainById(m.domain);
  const domainLabel = domain ? domainName(domain) : m.domain;
  const domainEmoji = domain?.emoji || '📚';
  const subject = state.schoolGame ? Rewards.subjectName(m.domain, state.lang) : '';
  box.innerHTML = `
    <div class="mission-question">
      <div class="mission-meta">
        <span class="domain-tag">${domainEmoji} ${esc(domainLabel)}</span>
        ${subject ? `<span class="subject-tag">${esc(t('subjectTag', { subject }))}</span>` : ''}
        ${m.teacherValidated ? `<span class="validated-tag">${t('validatedTag')}</span>` : ''}
      </div>
      <div class="mission-art">${renderMedia(m)}</div>
      <h3>${esc(m.prompt)}</h3>
      <button class="audio-btn" id="listenButton" type="button">${t('listen')}</button>
      <div class="answer-list">${m.choices.map(c => `
        <button class="answer" type="button" data-answer="${esc(c.id)}">${c.emoji ? c.emoji + ' ' : ''}${esc(c.label)}${c.imageUrl ? `<img src="${esc(c.imageUrl)}" alt="" style="max-width:50px">` : ''}</button>`).join('')}</div>
    </div>
    <div class="hint-row"><button id="hintButton" type="button">💡 ${t('hint')}</button></div>
    <div id="hintText" class="speech hidden" style="margin-top:12px"></div>`;
  box.querySelectorAll('.answer').forEach(b => b.addEventListener('click', () => submitAnswer(b.dataset.answer, b)));
  $('listenButton').addEventListener('click', () => AudioService.speak(m.prompt, state.lang));
  $('hintButton').addEventListener('click', fetchHint);
  if (young) setTimeout(() => AudioService.speak(m.prompt, state.lang), 350);
  setBuddyMessage(encourage());
}

function renderMedia(m) {
  if (m.media && (m.media.startsWith('http') || /\.(svg|png)$/.test(m.media))) return `<img src="${esc(m.media)}" alt="" style="max-width:140px;border-radius:12px">`;
  return `<span>${esc(m.media || '🎯')}</span>`;
}
const encourage = () => {
  const l = {
    fr: ['Choisis la bonne réponse pour avancer !', 'Tu peux le faire !', 'Réfléchis bien avant de répondre !'],
    en: ['Pick the right answer to move on!', 'You can do it!', 'Think carefully!'],
    ar: ['اختر الإجابة الصحيحة!', 'يمكنك ذلك!', 'فكر جيداً!']
  }[state.lang];
  return l[Math.floor(Math.random() * l.length)];
};

async function submitAnswer(answer, btn) {
  if (state.busy) return;
  state.busy = true;
  try {
    const r = await fetch(`/Home/Answer?id=${encodeURIComponent(state.sessionId)}`, {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ answer })
    });
    const d = await r.json();
    if (!r.ok) { state.busy = false; return; }

    const lostHeart = d.hearts < state.hearts, scoreUp = d.score > state.score;
    Object.assign(state, { hearts: d.hearts, score: d.score, maxScore: d.maxScore, current: d.index });
    updateHud();
    if (lostHeart) { $('hearts').classList.remove('hit'); void $('hearts').offsetWidth; $('hearts').classList.add('hit'); }
    if (scoreUp) { $('score').parentElement.classList.remove('pop'); void $('score').offsetWidth; $('score').parentElement.classList.add('pop'); }

    if (btn) {
      btn.classList.add(d.correct ? 'correct' : 'wrong');
      document.querySelectorAll('.answer').forEach(b => { if (b !== btn) b.disabled = true; });
    }
    setBuddyMessage(d.message);
    if (d.correct) { AudioService.play('correct'); setTimeout(() => AudioService.play('star'), 450); }
    else { AudioService.play('wrong'); if (lostHeart) setTimeout(() => AudioService.play('heart'), 300); }

    if (d.correct && state.activeMissionCell !== null) {
      MazeRenderer.markMissionDone(state.activeMissionCell);
      state.activeMissionCell = null;
      state.currentMission = d.nextMission || null;
    }
    if (d.offerProgress !== undefined) updateOfferBar(d.offerProgress, d.offerUnlocked);

    if (d.finished) {
      setTimeout(() => showResults(d.hearts > 0, d.results), 900);
    } else if (d.correct) {
      setTimeout(() => {
        const allDone = !d.nextMission;
        $('missionContent').innerHTML = `<div class="mission-placeholder"><span>${allDone ? '🚪' : '🗺️'}</span><h3>${t(allDone ? 'allDone' : 'nextChest')}</h3><p>${t(allDone ? 'allDoneHint' : 'nextChestHint')}</p></div>`;
        state.busy = false; MazeRenderer.unlock();
        $('mazeCanvas').focus({ preventScroll: true });
      }, 900);
    } else if (d.nextMission) {
      setTimeout(() => { renderMission(d.nextMission); state.busy = false; }, 700);
    } else state.busy = false;
  } catch { state.busy = false; }
}

async function fetchHint() {
  if (!state.sessionId) return;
  try {
    const d = await (await fetch(`/Home/Hint?id=${encodeURIComponent(state.sessionId)}`)).json();
    if (d.hint) {
      AudioService.play('hint');
      const ht = $('hintText'); if (ht) { ht.textContent = '💡 ' + d.hint; ht.classList.remove('hidden'); }
      setBuddyMessage('💡 ' + d.hint); AudioService.speak(d.hint, state.lang);
    }
  } catch {}
}

function updateHud() {
  const h = Math.max(0, state.hearts);
  $('hearts').textContent = '❤️ '.repeat(h) + '🖤 '.repeat(3 - h);
  $('score').textContent = state.score;
  $('progressText').textContent = `${state.current} / ${state.total}`;
  $('progressBar').style.width = (state.total ? state.current / state.total * 100 : 0) + '%';
}
function updateOfferBar(pct, unlocked) {
  $('offerBar').style.width = Math.min(100, pct / state.offerThreshold * 100) + '%';
  $('offerPct').textContent = Math.round(pct) + '%';
  if (unlocked && !state.offerUnlocked) { state.offerUnlocked = true; setBuddyMessage(t('offerUnlocked')); AudioService.play('badge'); }
}
function setBuddyMessage(msg) { const el = $('buddyMessage'); if (el) el.textContent = msg; }

// ═══════════════════════════════ Résultats ═══════════════════════════════
async function showResults(won, results = []) {
  $('resultEmoji').textContent = won ? '🏆' : '💪';
  $('resultTitle').textContent = t(won ? 'winTitle' : 'loseTitle');
  $('resultText').textContent = won ? t('winText', { s: state.score, m: state.maxScore }) : t('loseText');
  $('finalScore').textContent = state.score; $('finalMax').textContent = state.maxScore;
  $('finalStarsRow').textContent = '⭐'.repeat(state.score) + '☆'.repeat(Math.max(0, state.maxScore - state.score));
  $('resultDetails').innerHTML = results.map(r => `
    <div class="result-line"><div><span>${esc(r.media || '🎯')} ${esc(r.prompt)}</span>
      ${r.stars < 3 && r.explanation ? `<div class="result-explain">💡 ${esc(r.explanation)}</div>` : ''}</div>
      <span class="result-stars">${'⭐'.repeat(r.stars)}${'☆'.repeat(3 - r.stars)}</span></div>`).join('');

  // Bon cadeau (serveur)
  let voucher = null;
  $('voucherZone').classList.add('hidden');
  if (won) {
    try {
      const vr = await fetch(`/Home/Voucher?id=${encodeURIComponent(state.sessionId)}`);
      if (vr.ok) {
        const vd = await vr.json();
        if (vd.success) {
          voucher = vd.voucher;
          $('voucherCode').textContent = voucher.code;
          if (voucher.qrDataUrl) { $('voucherQr').src = voucher.qrDataUrl; $('voucherQr').style.display = 'block'; }
          $('voucherZone').classList.remove('hidden');
        }
      }
    } catch {}
  }

  // Récompenses : XP, pièces, badges, niveau
  const res = Rewards.recordGame({ won, stars: state.score, maxStars: state.maxScore, results, school: state.schoolGame, voucher });
  $('gains').innerHTML = res ? `
    <div class="gain">✨ ${t('xpGain')}<b>+${res.xp}</b></div>
    <div class="gain">🪙 ${t('coinGain')}<b>+${res.coins}</b></div>
    ${res.levelUp ? `<div class="gain">🚀 <b>${t('levelUp', { n: res.levelUp })}</b></div>` : ''}` : '';
  const L = state.lang;
  $('newBadges').innerHTML = res && res.newBadges.length ? `<h3 style="color:var(--yellow);margin-bottom:6px">${t('newBadges')}</h3>` +
    res.newBadges.map(b => `<div class="nb"><span class="ico">${b.e}</span><div>${esc(b[L] || b.fr)}<small>${esc(b['d' + L] || b.dfr)}</small></div></div>`).join('') : '';

  $('resultModal').classList.remove('hidden');
  renderChip();
  if (won) { AudioService.play('win'); FX.rain(110); setTimeout(() => FX.burst(innerWidth / 2, innerHeight / 3, 90), 400); }
  else AudioService.play('lose');
  if (res && res.levelUp) setTimeout(() => AudioService.play('levelup'), 1300);
  else if (res && res.newBadges.length) setTimeout(() => AudioService.play('badge'), 1300);
  setTimeout(() => AudioService.speak($('resultTitle').textContent, state.lang), 1600);
}

function shareScore() {
  const text = t('shareText', { s: state.score, m: state.maxScore });
  if (navigator.share) navigator.share({ title: 'عبقرينو', text }).catch(() => {});
  else if (navigator.clipboard) navigator.clipboard.writeText(text).then(() => toast('📋 ' + text));
}

// ═══════════════════════════════ Initialisation ═══════════════════════════════
document.addEventListener('DOMContentLoaded', () => {
  FX.init();
  let lang = 'fr';
  try { lang = localStorage.getItem('mmk_lang') || 'fr'; } catch {}
  setLanguage(['fr', 'en', 'ar'].includes(lang) ? lang : 'fr', false);

  document.querySelectorAll('.lang-btn').forEach(b => b.addEventListener('click', () => {
    AudioService.play('click'); setLanguage(b.dataset.lang); state.pseudos = []; rerender();
  }));
  $('playerChip').addEventListener('click', () => { if (Rewards.current()?.profile) { AudioService.play('click'); openDash('home'); } });

  // Accueil
  $('shuffleBtn').addEventListener('click', () => { AudioService.play('whoosh'); state.pickedPseudo = null; state.pseudos = Rewards.randomPseudos(state.lang); state.pseudoLang = state.lang; renderWelcome(); });

  // Profil
  $('profBack').addEventListener('click', () => { AudioService.play('click'); if (Rewards.current()?.profile) openDash(); else openWelcome(); });
  $('saveProfile').addEventListener('click', () => {
    const d = state.draft;
    if (!d.age || d.domains.length < Rewards.MIN_DOMAINS) { $('profileError').textContent = t('profileErr', { min: Rewards.MIN_DOMAINS }); return; }
    Rewards.saveProfile({ age: d.age, grade: d.grade, domains: [...d.domains], school: d.school && !!d.grade && premiumOk(), lang: state.lang });
    AudioService.play('badge'); FX.burst(innerWidth / 2, innerHeight / 2, 80);
    state.tab = 'home'; openDash();
  });

  // Jeu
  document.addEventListener('maze:missionCell', e => {
    state.activeMissionCell = e.detail.cell;
    if (state.currentMission) { renderMission(state.currentMission); setBuddyMessage(`${t('chestTitle')} ${encourage()}`); }
  });
  document.addEventListener('maze:goal', completeMaze);
  document.addEventListener('maze:goalLocked', () => { AudioService.play('bump'); setBuddyMessage(t('goalLocked')); });
  MazeRenderer.init($('mazeCanvas'));
  $('agentHelp').addEventListener('click', fetchHint);
  $('agentRules').addEventListener('click', () => { setBuddyMessage(t('rulesText')); AudioService.speak(t('rulesText'), state.lang); });
  $('quitButton').addEventListener('click', () => { if (confirm(t('quitConfirm'))) { AudioService.stopSpeech(); state.sessionId = ''; openDash('home'); } });

  // Résultats
  $('restartButton').addEventListener('click', () => { $('resultModal').classList.add('hidden'); startGame(); });
  $('dashButton').addEventListener('click', () => { AudioService.play('click'); state.sessionId = ''; openDash('home'); });
  $('shareButton').addEventListener('click', shareScore);

  route();
  loadContentStats();
  loadPremium();
});

async function completeMaze() {
  if (state.busy) return;
  state.busy = true;
  try {
    const r = await fetch(`/Home/CompleteMaze?id=${encodeURIComponent(state.sessionId)}`, { method: 'POST' });
    const data = await r.json();
    if (!r.ok) { setBuddyMessage(data.message || t('err')); MazeRenderer.unlock(); state.busy = false; return; }
    MazeRenderer.burst(MazeRenderer.getGoalCell(), 40);
    state.busy = false;
    await showResults(true, data.results || []);
  } catch { MazeRenderer.unlock(); state.busy = false; setBuddyMessage(t('netErr')); }
}
