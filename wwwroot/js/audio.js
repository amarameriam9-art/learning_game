/**
 * audio.js — ambiance sonore façon jeux arcade (aucun fichier audio : tout est synthétisé
 * avec la Web Audio API) + lecture vocale des questions.
 *
 *   AudioService.play('correct')        effet sonore
 *   AudioService.music('menu'|'game')   musique de fond en boucle
 *   AudioService.speak(texte, 'fr')     voix (navigateur, sinon serveur /Home/Tts)
 */
const AudioService = (() => {
  // ── Préférences ───────────────────────────────────────────────────────────
  const read = (k, d) => { try { const v = localStorage.getItem(k); return v === null ? d : v === '1'; } catch { return d; } };
  const write = (k, v) => { try { localStorage.setItem(k, v ? '1' : '0'); } catch {} };
  let musicOn = read('mmk_music', true);
  let sfxOn = read('mmk_sfx', true);

  // ── Contexte audio ───────────────────────────────────────────────────────
  let ctx = null, master, sfxBus, musicBus, noiseBuf;
  function ensure() {
    if (!ctx) {
      const AC = window.AudioContext || window.webkitAudioContext;
      if (!AC) return null;
      ctx = new AC();
      master = ctx.createGain(); master.gain.value = 0.9;
      const comp = ctx.createDynamicsCompressor();
      master.connect(comp); comp.connect(ctx.destination);
      sfxBus = ctx.createGain(); sfxBus.gain.value = 0.55; sfxBus.connect(master);
      musicBus = ctx.createGain(); musicBus.gain.value = 0.17; musicBus.connect(master);
      noiseBuf = ctx.createBuffer(1, ctx.sampleRate, ctx.sampleRate);
      const d = noiseBuf.getChannelData(0);
      for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
    }
    if (ctx.state === 'suspended') ctx.resume();
    return ctx;
  }

  const hz = m => 440 * Math.pow(2, (m - 69) / 12);   // numéro MIDI → fréquence

  /** Une note : oscillateur + enveloppe. */
  function tone(bus, { f, t = 0, d = 0.15, type = 'square', v = 0.3, slide = 0, a = 0.005 }) {
    const c = ctx, t0 = c.currentTime + t;
    const o = c.createOscillator(), g = c.createGain();
    o.type = type; o.frequency.setValueAtTime(f, t0);
    if (slide) o.frequency.exponentialRampToValueAtTime(Math.max(30, f + slide), t0 + d);
    g.gain.setValueAtTime(0.0001, t0);
    g.gain.exponentialRampToValueAtTime(v, t0 + a);
    g.gain.exponentialRampToValueAtTime(0.0001, t0 + d);
    o.connect(g); g.connect(bus);
    o.start(t0); o.stop(t0 + d + 0.03);
  }
  function noise(bus, { t = 0, d = 0.08, v = 0.2, hp = 6000 }) {
    const c = ctx, t0 = c.currentTime + t;
    const s = c.createBufferSource(); s.buffer = noiseBuf;
    const f = c.createBiquadFilter(); f.type = 'highpass'; f.frequency.value = hp;
    const g = c.createGain();
    g.gain.setValueAtTime(v, t0); g.gain.exponentialRampToValueAtTime(0.0001, t0 + d);
    s.connect(f); f.connect(g); g.connect(bus);
    s.start(t0, Math.random() * 0.5); s.stop(t0 + d + 0.02);
  }

  // ── Effets sonores ───────────────────────────────────────────────────────
  const arp = (notes, step, o) => notes.forEach((m, i) => tone(sfxBus, { f: hz(m), t: i * step, ...o }));
  const SFX = {
    click:   () => tone(sfxBus, { f: 660, d: 0.07, v: 0.25, type: 'triangle' }),
    select:  () => arp([72, 79], 0.06, { d: 0.12, v: 0.25, type: 'triangle' }),
    unselect:() => tone(sfxBus, { f: 440, d: 0.1, v: 0.2, type: 'triangle', slide: -140 }),
    step:    () => { tone(sfxBus, { f: 330 + Math.random() * 40, d: 0.05, v: 0.12, type: 'square' }); },
    bump:    () => tone(sfxBus, { f: 130, d: 0.12, v: 0.3, type: 'sawtooth', slide: -50 }),
    chest:   () => { arp([60, 64, 67, 72, 76], 0.07, { d: 0.18, v: 0.25, type: 'square' }); noise(sfxBus, { d: 0.15, v: 0.1 }); },
    correct: () => arp([72, 76, 79, 84], 0.09, { d: 0.2, v: 0.28, type: 'square' }),
    star:    () => arp([84, 88], 0.08, { d: 0.14, v: 0.2, type: 'triangle' }),
    wrong:   () => { tone(sfxBus, { f: 220, d: 0.22, v: 0.3, type: 'sawtooth', slide: -90 }); tone(sfxBus, { f: 165, t: 0.15, d: 0.3, v: 0.3, type: 'sawtooth', slide: -60 }); },
    heart:   () => tone(sfxBus, { f: 300, d: 0.25, v: 0.25, type: 'triangle', slide: -180 }),
    hint:    () => arp([79, 83, 86], 0.07, { d: 0.18, v: 0.2, type: 'sine' }),
    coin:    () => { tone(sfxBus, { f: hz(83), d: 0.07, v: 0.22, type: 'square' }); tone(sfxBus, { f: hz(88), t: 0.07, d: 0.25, v: 0.22, type: 'square' }); },
    badge:   () => arp([67, 72, 76, 79, 84, 88], 0.08, { d: 0.25, v: 0.25, type: 'triangle' }),
    levelup: () => arp([60, 64, 67, 72, 67, 72, 76, 84], 0.09, { d: 0.22, v: 0.28, type: 'square' }),
    win:     () => { arp([72, 72, 72, 76, 74, 77, 79, 84], 0.13, { d: 0.3, v: 0.28, type: 'square' }); arp([48, 55, 60, 67], 0.26, { d: 0.5, v: 0.2, type: 'triangle' }); },
    lose:    () => arp([67, 64, 60, 55], 0.2, { d: 0.35, v: 0.25, type: 'triangle' }),
    gate:    () => arp([55, 60, 64, 67, 72, 76, 79], 0.06, { d: 0.25, v: 0.22, type: 'square' }),
    whoosh:  () => noise(sfxBus, { d: 0.25, v: 0.15, hp: 1500 })
  };
  function play(name) {
    if (!sfxOn || !SFX[name]) return;
    if (!ensure()) return;
    try { SFX[name](); } catch {}
  }

  // ── Musique de fond (séquenceur 16ᵉ de temps, composée en direct) ──────────
  // Progression C – Am – F – G, gamme pentatonique pour que tout sonne juste.
  const CHORDS = [[48, 55, 60, 64], [45, 52, 57, 60], [41, 48, 53, 57], [43, 50, 55, 59]];
  const PENTA = [0, 2, 4, 7, 9];
  const TRACKS = {
    menu: { bpm: 96,  lead: 'triangle', leadV: 0.5, bassV: 0.55, drums: false, density: 0.55 },
    game: { bpm: 132, lead: 'square',   leadV: 0.32, bassV: 0.6,  drums: true,  density: 0.7 }
  };
  let current = null, timer = null, nextTime = 0, stepIdx = 0, motif = [];

  function newMotif(chord) {
    const root = chord[0] + 24;
    return Array.from({ length: 16 }, (_, i) => {
      const strong = i % 4 === 0;
      if (!strong && Math.random() > TRACKS[current].density) return null;
      const deg = PENTA[Math.floor(Math.random() * PENTA.length)] + (Math.random() < 0.3 ? 12 : 0);
      return root + deg;
    });
  }

  function schedule() {
    const T = TRACKS[current]; if (!T || !ctx) return;
    const sixteenth = 60 / T.bpm / 4;
    while (nextTime < ctx.currentTime + 0.25) {
      const bar = Math.floor(stepIdx / 16) % 4, s = stepIdx % 16;
      const chord = CHORDS[bar];
      const t = Math.max(0, nextTime - ctx.currentTime);
      if (s === 0) motif = newMotif(chord);
      // basse
      if (s % 4 === 0 || (T.drums && s % 4 === 2)) tone(musicBus, { f: hz(chord[0] - 12 + (s % 8 === 4 ? 7 : 0)), t, d: sixteenth * 3, type: 'triangle', v: T.bassV });
      // arpège de fond
      if (s % 2 === 0) tone(musicBus, { f: hz(chord[(s / 2) % 4] + 12), t, d: sixteenth * 1.6, type: 'sine', v: 0.22 });
      // mélodie
      if (motif[s]) tone(musicBus, { f: hz(motif[s]), t, d: sixteenth * 1.8, type: T.lead, v: T.leadV * 0.5 });
      // percussions
      if (T.drums) {
        if (s % 4 === 0) tone(musicBus, { f: 110, t, d: 0.12, type: 'sine', v: 0.7, slide: -70 });
        if (s % 8 === 4) noise(musicBus, { t, d: 0.1, v: 0.25, hp: 1800 });
        if (s % 2 === 1) noise(musicBus, { t, d: 0.03, v: 0.1, hp: 7000 });
      }
      nextTime += sixteenth; stepIdx++;
    }
  }

  function music(track) {
    current = track || current;
    if (!musicOn || !current) return;
    if (!ensure()) return;
    if (timer) return;
    nextTime = ctx.currentTime + 0.05; stepIdx = 0; motif = [];
    timer = setInterval(schedule, 80);
  }
  function stopTimer() { if (timer) { clearInterval(timer); timer = null; } }
  function setTrack(track) {
    if (track === current && timer) return;
    stopTimer(); current = track;
    if (musicOn && ctx && ctx.state === 'running') music(track);
    else if (musicOn) pendingStart = true;
  }
  let pendingStart = false;

  /** Les navigateurs exigent un geste de l'utilisateur avant de jouer du son. */
  function unlockOnGesture() {
    const go = () => {
      ensure();
      if (musicOn && current && !timer) music(current);
      pendingStart = false;
    };
    ['pointerdown', 'keydown', 'touchstart'].forEach(ev => document.addEventListener(ev, go, { passive: true }));
  }

  function toggleMusic() {
    musicOn = !musicOn; write('mmk_music', musicOn);
    if (musicOn) { if (current) music(current); } else stopTimer();
    refreshButtons(); return musicOn;
  }
  function toggleSfx() {
    sfxOn = !sfxOn; write('mmk_sfx', sfxOn);
    if (!sfxOn) { stopSpeech(); }
    refreshButtons(); if (sfxOn) play('click'); return sfxOn;
  }
  function refreshButtons() {
    const m = document.getElementById('musicBtn'), s = document.getElementById('sfxBtn');
    if (m) { m.textContent = musicOn ? '🎵' : '🔇'; m.classList.toggle('off', !musicOn); m.setAttribute('aria-pressed', String(musicOn)); }
    if (s) { s.textContent = sfxOn ? '🔊' : '🔈'; s.classList.toggle('off', !sfxOn); s.setAttribute('aria-pressed', String(sfxOn)); }
  }

  // ── Voix (Web Speech API ; sinon MP3 depuis /Home/Tts) ──────────────────────
  const synth = window.speechSynthesis;
  let voices = [];
  const PREFERRED = {
    ar: ['ar-TN', 'ar-SA', 'ar-EG', 'ar-AE', 'ar-DZ', 'ar-MA'],
    fr: ['fr-FR', 'fr-CA', 'fr-BE'],
    en: ['en-US', 'en-GB']
  };
  const loadVoices = () => { if (synth) voices = synth.getVoices() || []; return voices; };
  loadVoices();
  if (synth && 'onvoiceschanged' in synth) synth.addEventListener('voiceschanged', loadVoices);
  const norm = l => (l || '').toLowerCase().replace('_', '-');

  function pickVoice(lang) {
    const pool = loadVoices().filter(v => norm(v.lang).startsWith(lang));
    if (!pool.length) return null;
    for (const code of PREFERRED[lang] || []) {
      const best = pool.find(v => norm(v.lang) === norm(code) && /natural|online/i.test(v.name))
               || pool.find(v => norm(v.lang) === norm(code));
      if (best) return best;
    }
    return pool[0];
  }
  const hasVoice = lang => !!pickVoice(lang);

  let currentAudio = null, token = 0;
  function chunk(text, max = 180) {
    const sentences = String(text).split(/(?<=[.!?؟،,;:])\s+/);
    const out = []; let cur = '';
    for (const s of sentences) {
      if ((cur + ' ' + s).trim().length > max) {
        if (cur) out.push(cur);
        let rest = s;
        while (rest.length > max) {
          let cut = rest.lastIndexOf(' ', max); if (cut < 1) cut = max;
          out.push(rest.slice(0, cut)); rest = rest.slice(cut).trim();
        }
        cur = rest;
      } else cur = (cur + ' ' + s).trim();
    }
    if (cur) out.push(cur);
    return out;
  }
  function stopRemote() { token++; if (currentAudio) { currentAudio.pause(); currentAudio = null; } }
  function stopSpeech() { stopRemote(); if (synth) synth.cancel(); duck(false); }

  function duck(on) { if (musicBus && ctx) musicBus.gain.setTargetAtTime(on ? 0.05 : 0.17, ctx.currentTime, 0.1); }

  function speakRemote(text, lang, onFail) {
    stopRemote();
    const my = token, parts = chunk(text); let i = 0;
    const fail = () => { if (my === token && onFail) { const f = onFail; onFail = null; f(); } };
    const next = () => {
      if (my !== token) return;
      if (i >= parts.length) { duck(false); return; }
      const a = new Audio(`/Home/Tts?lang=${lang}&text=${encodeURIComponent(parts[i++])}`);
      currentAudio = a; a.onended = next; a.onerror = fail;
      a.play().catch(fail);
    };
    duck(true); next();
  }
  function speakNative(text, lang) {
    if (!synth || !text) return;
    const voice = pickVoice(lang);
    const u = new SpeechSynthesisUtterance(String(text));
    if (voice) { u.voice = voice; u.lang = voice.lang; }
    else u.lang = lang === 'ar' ? 'ar-SA' : lang === 'en' ? 'en-US' : 'fr-FR';
    u.rate = lang === 'ar' ? 0.85 : 0.95; u.pitch = 1.15;
    u.onstart = () => duck(true); u.onend = () => duck(false); u.onerror = () => duck(false);
    synth.cancel();
    setTimeout(() => synth.speak(u), 60);
  }
  function speak(text, lang = 'fr') {
    if (!sfxOn || !text) return;
    ensure();
    if (lang === 'ar' || !synth || !pickVoice(lang)) { speakRemote(text, lang, () => speakNative(text, lang)); return; }
    stopRemote(); speakNative(text, lang);
  }

  document.addEventListener('DOMContentLoaded', () => {
    refreshButtons();
    document.getElementById('musicBtn')?.addEventListener('click', toggleMusic);
    document.getElementById('sfxBtn')?.addEventListener('click', toggleSfx);
    unlockOnGesture();
  });

  return {
    play, music: setTrack, stopMusic: () => { stopTimer(); }, toggleMusic, toggleSfx, speak, stopSpeech, hasVoice,
    isMusicOn: () => musicOn, isSfxOn: () => sfxOn, unlock: ensure
  };
})();
