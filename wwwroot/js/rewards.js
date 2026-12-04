/**
 * rewards.js — profils joueurs, XP, pièces, badges, boutique de héros,
 * défi du jour, matières scolaires (Pack scolaire Premium) et pseudos.
 * Tout est stocké dans le navigateur (localStorage) : aucune donnée personnelle envoyée.
 */
const Rewards = (() => {
  const KEY = 'mmk2_store';
  const MAX_DOMAINS = 3, MIN_DOMAINS = 2;

  // ── Pseudos proposés (l'enfant n'écrit rien : il choisit) ────────────────
  const ANIMALS = [
    { e: '🦁', fr: 'Lion', en: 'Lion', ar: 'الأسد' },
    { e: '🐼', fr: 'Panda', en: 'Panda', ar: 'الباندا' },
    { e: '🦊', fr: 'Renard', en: 'Fox', ar: 'الثعلب' },
    { e: '🐬', fr: 'Dauphin', en: 'Dolphin', ar: 'الدولفين' },
    { e: '🐉', fr: 'Dragon', en: 'Dragon', ar: 'التنين' },
    { e: '🦉', fr: 'Hibou', en: 'Owl', ar: 'البومة', f: true },
    { e: '🐯', fr: 'Tigre', en: 'Tiger', ar: 'النمر' },
    { e: '🐨', fr: 'Koala', en: 'Koala', ar: 'الكوالا' },
    { e: '🤖', fr: 'Robot', en: 'Robot', ar: 'الروبوت' },
    { e: '🚀', fr: 'Fusée', en: 'Rocket', ar: 'الصاروخ' },
    { e: '🦄', fr: 'Licorne', en: 'Unicorn', ar: 'الحصان' },
    { e: '🐧', fr: 'Pingouin', en: 'Penguin', ar: 'البطريق' }
  ];
  const ADJ = {
    fr: ['Rapide', 'Brave', 'Magique', 'Cosmique', 'Super', 'Agile', 'Habile', 'Sympa'],
    en: ['Swift', 'Brave', 'Magic', 'Cosmic', 'Super', 'Agile', 'Clever', 'Happy'],
    ar: [['السريع', 'السريعة'], ['الشجاع', 'الشجاعة'], ['السحري', 'السحرية'], ['الكوني', 'الكونية'],
         ['الخارق', 'الخارقة'], ['الرشيق', 'الرشيقة'], ['الذكي', 'الذكية'], ['المرح', 'المرحة']]
  };
  function randomPseudos(lang, n = 8) {
    const out = [], used = new Set();
    let guard = 0;
    while (out.length < n && guard++ < 200) {
      const a = ANIMALS[Math.floor(Math.random() * ANIMALS.length)];
      const j = Math.floor(Math.random() * ADJ.fr.length);
      const name = lang === 'ar' ? `${a.ar} ${ADJ.ar[j][a.f ? 1 : 0]}`
                 : lang === 'en' ? `${ADJ.en[j]} ${a.en}`
                 : `${a.fr} ${ADJ.fr[j]}`;
      if (used.has(name) || used.has(a.e)) continue;   // une seule fois chaque avatar à l'écran
      used.add(name); used.add(a.e);
      out.push({ name, avatar: a.e });
    }
    return out;
  }

  // ── Héros de la boutique (apparence dans le labyrinthe) ──────────────────
  const SKINS = [
    { id: 'fox',     e: '🦊', cost: 0,   fr: 'Zouzou le renard', en: 'Zouzou the fox', ar: 'زوزو الثعلب' },
    { id: 'panda',   e: '🐼', cost: 40,  fr: 'Panda zen', en: 'Zen panda', ar: 'باندا الهادئ' },
    { id: 'lion',    e: '🦁', cost: 70,  fr: 'Lion courageux', en: 'Brave lion', ar: 'الأسد الشجاع' },
    { id: 'frog',    e: '🐸', cost: 90,  fr: 'Grenouille sauteuse', en: 'Jumpy frog', ar: 'الضفدع القفّاز' },
    { id: 'robot',   e: '🤖', cost: 140, fr: 'Robot malin', en: 'Smart robot', ar: 'الروبوت الذكي' },
    { id: 'unicorn', e: '🦄', cost: 200, fr: 'Licorne magique', en: 'Magic unicorn', ar: 'الحصان السحري' },
    { id: 'dragon',  e: '🐲', cost: 280, fr: 'Dragon cosmique', en: 'Cosmic dragon', ar: 'التنين الكوني' },
    { id: 'alien',   e: '👽', cost: 350, fr: 'Alien curieux', en: 'Curious alien', ar: 'الفضائي الفضولي' }
  ];

  // ── Badges ───────────────────────────────────────────────────────────────
  // check(p, ctx) : p = progression du joueur, ctx = dernière partie (ou null)
  const BADGES = [
    { id: 'first',   e: '🌟', fr: 'Premier pas', en: 'First steps', ar: 'الخطوة الأولى',
      dfr: 'Termine ta première partie', den: 'Finish your first game', dar: 'أنهِ أول لعبة',
      check: p => p.games >= 1 },
    { id: 'win1',    e: '🏆', fr: 'Premier trophée', en: 'First trophy', ar: 'أول كأس',
      dfr: 'Gagne une aventure', den: 'Win an adventure', dar: 'اربح مغامرة',
      check: p => p.wins >= 1 },
    { id: 'perfect', e: '💎', fr: 'Sans faute', en: 'Flawless', ar: 'بلا أخطاء',
      dfr: 'Gagne 3 étoiles à chaque mission', den: 'Get 3 stars on every mission', dar: 'احصل على 3 نجوم في كل مهمة',
      check: (p, c) => !!c && c.won && c.maxStars > 0 && c.stars === c.maxStars },
    { id: 'stars25', e: '⭐', fr: 'Chasseur d’étoiles', en: 'Star hunter', ar: 'صائد النجوم',
      dfr: 'Récolte 25 étoiles', den: 'Collect 25 stars', dar: 'اجمع 25 نجمة',
      check: p => p.stars >= 25 },
    { id: 'stars100', e: '🌠', fr: 'Pluie d’étoiles', en: 'Star shower', ar: 'مطر النجوم',
      dfr: 'Récolte 100 étoiles', den: 'Collect 100 stars', dar: 'اجمع 100 نجمة',
      check: p => p.stars >= 100 },
    { id: 'streak3', e: '🔥', fr: 'En feu !', en: 'On fire!', ar: 'مشتعل!',
      dfr: 'Joue 3 jours de suite', den: 'Play 3 days in a row', dar: 'العب 3 أيام متتالية',
      check: p => p.bestStreak >= 3 },
    { id: 'streak7', e: '🌈', fr: 'Champion de la semaine', en: 'Week champion', ar: 'بطل الأسبوع',
      dfr: 'Joue 7 jours de suite', den: 'Play 7 days in a row', dar: 'العب 7 أيام متتالية',
      check: p => p.bestStreak >= 7 },
    { id: 'explorer', e: '🧭', fr: 'Grand explorateur', en: 'Great explorer', ar: 'مستكشف كبير',
      dfr: 'Visite 6 mondes différents', den: 'Visit 6 different worlds', dar: 'زر 6 عوالم مختلفة',
      check: p => Object.keys(p.domainStars).length >= 6 },
    { id: 'games10', e: '🎮', fr: 'Joueur fidèle', en: 'Loyal player', ar: 'لاعب وفيّ',
      dfr: 'Joue 10 parties', den: 'Play 10 games', dar: 'العب 10 ألعاب',
      check: p => p.games >= 10 },
    { id: 'school',  e: '🎓', fr: 'Élève modèle', en: 'Model student', ar: 'تلميذ نموذجي',
      dfr: 'Gagne une aventure avec le Pack scolaire', den: 'Win with the School Pack', dar: 'اربح مغامرة بالحزمة المدرسية',
      check: (p, c) => !!c && c.won && c.school },
    { id: 'rich',    e: '🪙', fr: 'Petit trésor', en: 'Little treasure', ar: 'كنز صغير',
      dfr: 'Gagne 200 pièces en tout', den: 'Earn 200 coins in total', dar: 'اكسب 200 عملة في المجموع',
      check: p => p.totalCoins >= 200 },
    { id: 'level5',  e: '🚀', fr: 'Niveau 5', en: 'Level 5', ar: 'المستوى 5',
      dfr: 'Atteins le niveau 5', den: 'Reach level 5', dar: 'ابلغ المستوى 5',
      check: p => levelOf(p.xp) >= 5 }
  ];

  // ── Matières scolaires (Pack scolaire Premium) ───────────────────────────
  // Correspondance monde de jeu → matière du programme. Les mondes absents
  // (culture générale, cuisine, inventions…) ne sont pas liés au programme.
  const SUBJECTS = {
    math:     { fr: 'Mathématiques', en: 'Mathematics', ar: 'الرياضيات', e: '➗' },
    logic:    { fr: 'Mathématiques · raisonnement', en: 'Maths · reasoning', ar: 'الرياضيات · التفكير', e: '🧩' },
    language: { fr: 'Langues (français · anglais)', en: 'Languages (French · English)', ar: 'اللغات (فرنسية · إنجليزية)', e: '🗣️' },
    reading:  { fr: 'Lecture et expression', en: 'Reading & writing', ar: 'القراءة والتعبير', e: '📖' },
    science:  { fr: 'Éveil scientifique', en: 'Science', ar: 'الإيقاظ العلمي', e: '🔬' },
    animals:  { fr: 'Sciences du vivant', en: 'Life science', ar: 'علوم الحياة', e: '🌿' },
    space:    { fr: 'Sciences · astronomie', en: 'Science · astronomy', ar: 'العلوم · الفلك', e: '🪐' },
    eco:      { fr: 'Éducation à l’environnement', en: 'Environment education', ar: 'التربية البيئية', e: '🌱' },
    geo:      { fr: 'Géographie', en: 'Geography', ar: 'الجغرافيا', e: '🗺️' },
    history:  { fr: 'Histoire', en: 'History', ar: 'التاريخ', e: '🏛️' },
    coding:   { fr: 'Informatique', en: 'Computing', ar: 'الإعلامية', e: '💻' },
    internet: { fr: 'Éducation numérique et civique', en: 'Digital & civic education', ar: 'التربية الرقمية والمدنية', e: '🛡️' },
    arts:     { fr: 'Éducation artistique', en: 'Art education', ar: 'التربية التشكيلية', e: '🎨' },
    music:    { fr: 'Éducation musicale', en: 'Music education', ar: 'التربية الموسيقية', e: '🎵' },
    sport:    { fr: 'Éducation physique et santé', en: 'PE & health', ar: 'التربية البدنية والصحة', e: '⚽' }
  };
  const isSchoolDomain = id => !!SUBJECTS[id];
  const subjectName = (id, lang) => (SUBJECTS[id] ? SUBJECTS[id][lang] || SUBJECTS[id].fr : '');

  // ── Niveaux ──────────────────────────────────────────────────────────────
  const XP_PER_LEVEL = 100;
  const levelOf = xp => Math.floor(xp / XP_PER_LEVEL) + 1;
  const xpInLevel = xp => xp % XP_PER_LEVEL;

  // ── Stockage ─────────────────────────────────────────────────────────────
  let store = { current: null, players: {} };
  function load() {
    try {
      const raw = localStorage.getItem(KEY);
      if (raw) store = Object.assign({ current: null, players: {} }, JSON.parse(raw));
    } catch {}
  }
  function persist() { try { localStorage.setItem(KEY, JSON.stringify(store)); } catch {} }
  load();

  const newProgress = () => ({
    xp: 0, coins: 20, totalCoins: 20, stars: 0, games: 0, wins: 0, bestPct: 0,
    streak: 0, bestStreak: 0, lastPlay: null,
    badges: {}, skins: ['fox'], skin: 'fox',
    domainStars: {}, domainMax: {}, vouchers: [], history: [],
    daily: { chestDate: null, questDate: null, questStars: 0, questClaimed: false }
  });
  const newPlayer = (name, avatar) => ({
    name, avatar, profile: null, progress: newProgress(), created: Date.now()
  });

  const today = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`; };
  const dayDiff = (a, b) => Math.round((new Date(b + 'T00:00:00') - new Date(a + 'T00:00:00')) / 86400000);

  function current() { return store.current ? store.players[store.current] || null : null; }
  function list() { return Object.values(store.players).sort((a, b) => (b.progress.lastPlay || '').localeCompare(a.progress.lastPlay || '')); }

  function select(name, avatar) {
    if (!store.players[name]) store.players[name] = newPlayer(name, avatar);
    store.current = name; persist();
    return store.players[name];
  }
  function logout() { store.current = null; persist(); }
  function saveProfile(profile) {
    const p = current(); if (!p) return;
    p.profile = profile; persist();
  }
  function remove(name) { delete store.players[name]; if (store.current === name) store.current = null; persist(); }

  // ── Défi / coffre du jour ────────────────────────────────────────────────
  const QUEST_TARGET = 5, QUEST_REWARD = 25;
  function dailyState() {
    const p = current(); if (!p) return null;
    const d = p.progress.daily, td = today();
    if (d.questDate !== td) { d.questDate = td; d.questStars = 0; d.questClaimed = false; }
    return {
      chestReady: d.chestDate !== td,
      questStars: d.questStars, questTarget: QUEST_TARGET,
      questDone: d.questStars >= QUEST_TARGET, questClaimed: d.questClaimed, questReward: QUEST_REWARD
    };
  }
  function claimChest() {
    const p = current(); const st = dailyState();
    if (!p || !st.chestReady) return 0;
    const gain = 10 + Math.floor(Math.random() * 11) + Math.min(p.progress.streak, 7) * 2;   // 10-20 + bonus de série
    p.progress.daily.chestDate = today();
    addCoins(p, gain); persist();
    return gain;
  }
  function claimQuest() {
    const p = current(); const st = dailyState();
    if (!p || !st.questDone || st.questClaimed) return 0;
    p.progress.daily.questClaimed = true;
    addCoins(p, QUEST_REWARD); persist();
    return QUEST_REWARD;
  }
  function addCoins(p, n) { p.progress.coins += n; p.progress.totalCoins += n; }

  // ── Boutique ─────────────────────────────────────────────────────────────
  function buySkin(id) {
    const p = current(); const s = SKINS.find(x => x.id === id);
    if (!p || !s || p.progress.skins.includes(id)) return { ok: false };
    if (p.progress.coins < s.cost) return { ok: false, reason: 'coins' };
    p.progress.coins -= s.cost; p.progress.skins.push(id); p.progress.skin = id; persist();
    return { ok: true };
  }
  function equipSkin(id) {
    const p = current();
    if (!p || !p.progress.skins.includes(id)) return false;
    p.progress.skin = id; persist(); return true;
  }
  const skinEmoji = () => { const p = current(); const s = SKINS.find(x => x.id === (p ? p.progress.skin : 'fox')); return s ? s.e : '🦊'; };

  // ── Fin de partie : XP, pièces, série, badges ────────────────────────────
  /**
   * @param {{won:boolean, stars:number, maxStars:number, results:Array, school:boolean, voucher?:object}} g
   * @returns résumé des gains pour l'écran de résultats
   */
  function recordGame(g) {
    const p = current(); if (!p) return null;
    const pr = p.progress, td = today();
    const levelBefore = levelOf(pr.xp);

    // Série de jours
    if (pr.lastPlay !== td) {
      pr.streak = pr.lastPlay && dayDiff(pr.lastPlay, td) === 1 ? pr.streak + 1 : 1;
      pr.bestStreak = Math.max(pr.bestStreak, pr.streak);
      pr.lastPlay = td;
    }

    const pct = g.maxStars ? Math.round(g.stars / g.maxStars * 100) : 0;
    const xp = g.stars * 10 + (g.won ? 25 : 5);
    const coins = g.stars * 3 + (g.won ? 10 : 0) + (g.won && pct === 100 ? 15 : 0);

    pr.xp += xp; pr.stars += g.stars; pr.games += 1; if (g.won) pr.wins += 1;
    pr.bestPct = Math.max(pr.bestPct, pct);
    addCoins(p, coins);

    for (const r of g.results || []) {
      pr.domainStars[r.domain] = (pr.domainStars[r.domain] || 0) + r.stars;
      pr.domainMax[r.domain] = (pr.domainMax[r.domain] || 0) + 3;
    }
    dailyState();
    pr.daily.questStars += g.stars;

    pr.history.unshift({ date: td, stars: g.stars, max: g.maxStars, won: g.won, school: !!g.school });
    pr.history = pr.history.slice(0, 8);
    if (g.voucher) {
      pr.vouchers.unshift({ code: g.voucher.code, value: g.voucher.value, date: td, expires: g.voucher.expiresAt || null });
      pr.vouchers = pr.vouchers.slice(0, 10);
    }

    const ctx = { won: g.won, stars: g.stars, maxStars: g.maxStars, school: !!g.school };
    const newBadges = [];
    for (const b of BADGES) {
      if (!pr.badges[b.id] && b.check(pr, ctx)) { pr.badges[b.id] = td; newBadges.push(b); }
    }
    persist();
    const levelAfter = levelOf(pr.xp);
    return { xp, coins, newBadges, levelUp: levelAfter > levelBefore ? levelAfter : 0 };
  }

  return {
    MAX_DOMAINS, MIN_DOMAINS, SKINS, BADGES, SUBJECTS, QUEST_TARGET,
    randomPseudos, isSchoolDomain, subjectName, levelOf, xpInLevel, XP_PER_LEVEL,
    current, list, select, logout, saveProfile, remove, persist,
    dailyState, claimChest, claimQuest, buySkin, equipSkin, skinEmoji, recordGame
  };
})();
