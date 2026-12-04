/**
 * MazeMind Kids — moteur du labyrinthe (rendu néon animé + déplacements).
 * - Déplacements case par case : flèches / WASD, clic ou toucher sur une case voisine, boutons.
 * - Une case mission verrouille le joueur jusqu'à la réponse ; les missions se font dans l'ordre.
 * - Décor statique pré-dessiné (rapide), éléments animés redessinés à chaque image.
 */
const MazeRenderer = (() => {
  let canvas, ctx, mazeData = null, bg = null;
  let playerCell = 0, drawX = 0, drawY = 0;           // position affichée (animée)
  let completed = new Set(), visited = new Set(), nextMissionIndex = 0, locked = false;
  let skin = '🦊', particles = [], raf = 0, dim = 320, dpr = 1;

  const C = {
    floorA: '#161c52', floorB: '#1b2262', wall: '#53e0ff', wallGlow: '#2aa7ff', border: '#9b7bff',
    mission: '#ff5fa8', missionNext: '#ffd23f', done: '#4cf2a0', goal: '#ffd23f', trail: '#53e0ff'
  };
  const ease = (a, b, k) => a + (b - a) * k;

  function init(el) {
    canvas = el; ctx = canvas.getContext('2d');
    canvas.addEventListener('click', onCanvasClick);
    canvas.addEventListener('touchend', e => {
      if (e.changedTouches && e.changedTouches[0]) { e.preventDefault(); onCanvasClick(e.changedTouches[0]); }
    }, { passive: false });
    window.addEventListener('keydown', onKeyDown);
    document.querySelectorAll('[data-move]').forEach(b => {
      b.addEventListener('click', () => attemptMove(b.dataset.move));
    });
    window.addEventListener('resize', () => { if (mazeData) { resize(); } });
  }

  function load(data, startCell = 0) {
    mazeData = data; playerCell = startCell;
    completed = new Set(); visited = new Set([startCell]); nextMissionIndex = 0; locked = false; particles = [];
    resize();
    const s = data.size; drawX = (playerCell % s) + .5; drawY = Math.floor(playerCell / s) + .5;
    start();
  }
  function start() { cancelAnimationFrame(raf); const loop = t => { frame(t); raf = requestAnimationFrame(loop); }; raf = requestAnimationFrame(loop); }
  function stop() { cancelAnimationFrame(raf); }

  function resize() {
    if (!mazeData || !canvas) return;
    const parentW = canvas.parentElement ? canvas.parentElement.clientWidth - 24 : 320;
    dim = Math.max(240, Math.min(parentW, 620));
    dpr = Math.max(1, Math.min(2, window.devicePixelRatio || 1));
    canvas.style.width = dim + 'px'; canvas.style.height = dim + 'px';
    canvas.width = Math.round(dim * dpr); canvas.height = Math.round(dim * dpr);
    buildBackground();
  }

  /** Sol + murs néon dessinés une seule fois dans un canvas hors écran. */
  function buildBackground() {
    const { size, hWalls, vWalls } = mazeData;
    bg = document.createElement('canvas'); bg.width = canvas.width; bg.height = canvas.height;
    const g = bg.getContext('2d'); g.setTransform(dpr, 0, 0, dpr, 0, 0);
    const cell = dim / size;
    for (let r = 0; r < size; r++) for (let c = 0; c < size; c++) {
      g.fillStyle = (r + c) % 2 ? C.floorA : C.floorB; g.fillRect(c * cell, r * cell, cell + .5, cell + .5);
    }
    // murs : trait large lumineux puis trait fin clair
    const wallPath = () => {
      g.beginPath();
      for (let r = 0; r < size; r++) for (let c = 0; c < size; c++) {
        const x = c * cell, y = r * cell;
        if (r < size - 1 && hWalls[r] && hWalls[r][c]) { g.moveTo(x, y + cell); g.lineTo(x + cell, y + cell); }
        if (c < size - 1 && vWalls[r] && vWalls[r][c]) { g.moveTo(x + cell, y); g.lineTo(x + cell, y + cell); }
      }
    };
    g.lineCap = 'round';
    g.shadowColor = C.wallGlow; g.shadowBlur = cell * .35;
    g.strokeStyle = C.wallGlow; g.lineWidth = Math.max(4, cell * .14); wallPath(); g.stroke();
    g.shadowBlur = 0; g.strokeStyle = C.wall; g.lineWidth = Math.max(2, cell * .06); wallPath(); g.stroke();
    // cadre
    g.shadowColor = C.border; g.shadowBlur = cell * .3; g.strokeStyle = C.border; g.lineWidth = Math.max(4, cell * .12);
    g.strokeRect(2, 2, dim - 4, dim - 4);
  }

  function frame(time) {
    if (!mazeData || !ctx || !bg) return;
    if (!canvas.offsetParent) return;                       // caché : on n'anime pas
    const { size, missionCells, goalCell } = mazeData;
    const cell = dim / size, t = time / 1000;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, dim, dim);
    ctx.drawImage(bg, 0, 0, dim, dim);

    // traces du chemin déjà parcouru
    ctx.fillStyle = 'rgba(83,224,255,.16)';
    visited.forEach(i => { ctx.beginPath(); ctx.arc((i % size + .5) * cell, (Math.floor(i / size) + .5) * cell, cell * .09, 0, 7); ctx.fill(); });

    ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    const fs = Math.max(14, cell * .6);

    // missions
    missionCells.forEach((idx, n) => {
      const cx = (idx % size + .5) * cell, cy = (Math.floor(idx / size) + .5) * cell;
      const done = completed.has(idx), isNext = n === nextMissionIndex;
      const pulse = .5 + .5 * Math.sin(t * 4 + n);
      const col = done ? C.done : isNext ? C.missionNext : C.mission;
      glowTile(cx, cy, cell, col, done ? .25 : isNext ? .35 + pulse * .3 : .22);
      ctx.font = `${fs * (isNext && !done ? 1 + pulse * .08 : 1)}px system-ui,"Apple Color Emoji","Segoe UI Emoji"`;
      ctx.fillText(done ? '✅' : '🎁', cx, cy + 1);
      if (!done) {
        ctx.font = `800 ${Math.max(9, cell * .22)}px Nunito,system-ui`; ctx.fillStyle = '#10143d';
        ctx.beginPath(); ctx.arc(cx + cell * .3, cy - cell * .3, cell * .16, 0, 7); ctx.fillStyle = col; ctx.fill();
        ctx.fillStyle = '#10143d'; ctx.fillText(String(n + 1), cx + cell * .3, cy - cell * .29);
      }
    });

    // porte de sortie
    {
      const cx = (goalCell % size + .5) * cell, cy = (Math.floor(goalCell / size) + .5) * cell;
      const open = nextMissionIndex >= missionCells.length;
      glowTile(cx, cy, cell, C.goal, open ? .35 + (.5 + .5 * Math.sin(t * 5)) * .35 : .12);
      ctx.font = `${fs}px system-ui,"Apple Color Emoji","Segoe UI Emoji"`; ctx.globalAlpha = open ? 1 : .55;
      ctx.fillText('🚪', cx, cy + 1); ctx.globalAlpha = 1;
      if (!open) { ctx.font = `${cell * .3}px system-ui`; ctx.fillText('🔒', cx + cell * .27, cy - cell * .27); }
    }

    // personnage : glisse vers sa case
    const tx = playerCell % size + .5, ty = Math.floor(playerCell / size) + .5;
    drawX = ease(drawX, tx, .32); drawY = ease(drawY, ty, .32);
    const px = drawX * cell, py = drawY * cell + Math.sin(t * 6) * cell * .03;
    ctx.fillStyle = 'rgba(0,0,0,.35)'; ctx.beginPath(); ctx.ellipse(px, py + cell * .32, cell * .26, cell * .08, 0, 0, 7); ctx.fill();
    const halo = ctx.createRadialGradient(px, py, 0, px, py, cell * .55);
    halo.addColorStop(0, 'rgba(255,210,63,.35)'); halo.addColorStop(1, 'rgba(255,210,63,0)');
    ctx.fillStyle = halo; ctx.beginPath(); ctx.arc(px, py, cell * .55, 0, 7); ctx.fill();
    ctx.font = `${fs * 1.05}px system-ui,"Apple Color Emoji","Segoe UI Emoji"`; ctx.fillStyle = '#fff';
    ctx.fillText(skin, px, py);

    drawParticles();
  }

  function glowTile(cx, cy, cell, color, alpha) {
    const g = ctx.createRadialGradient(cx, cy, 0, cx, cy, cell * .62);
    g.addColorStop(0, hexA(color, alpha + .15)); g.addColorStop(1, hexA(color, 0));
    ctx.fillStyle = g; ctx.fillRect(cx - cell * .62, cy - cell * .62, cell * 1.24, cell * 1.24);
  }
  function hexA(hex, a) {
    const n = parseInt(hex.slice(1), 16);
    return `rgba(${n >> 16},${(n >> 8) & 255},${n & 255},${Math.max(0, Math.min(1, a))})`;
  }

  // ── Particules (confettis lors d'un coffre réussi) ───────────────────────
  function burst(cellIdx, count = 26) {
    if (!mazeData) return;
    const s = mazeData.size, cell = dim / s;
    const cx = (cellIdx % s + .5) * cell, cy = (Math.floor(cellIdx / s) + .5) * cell;
    const cols = ['#ffd23f', '#ff5fa8', '#53e0ff', '#4cf2a0', '#9b7bff', '#ff9140'];
    for (let i = 0; i < count; i++) {
      const a = Math.random() * 6.283, v = 1.5 + Math.random() * 3.2;
      particles.push({ x: cx, y: cy, vx: Math.cos(a) * v, vy: Math.sin(a) * v - 1.5, life: 1, c: cols[i % cols.length], r: 2 + Math.random() * 3 });
    }
  }
  function drawParticles() {
    particles = particles.filter(p => p.life > 0);
    for (const p of particles) {
      p.x += p.vx; p.y += p.vy; p.vy += .12; p.life -= .02;
      ctx.globalAlpha = Math.max(0, p.life); ctx.fillStyle = p.c;
      ctx.fillRect(p.x, p.y, p.r, p.r);
    }
    ctx.globalAlpha = 1;
  }

  // ── Entrées ──────────────────────────────────────────────────────────────
  function onKeyDown(e) {
    const game = document.getElementById('game');
    if (!game || game.classList.contains('hidden')) return;
    const map = { ArrowUp: 'up', w: 'up', W: 'up', z: 'up', Z: 'up', ArrowDown: 'down', s: 'down', S: 'down',
      ArrowLeft: 'left', a: 'left', A: 'left', q: 'left', Q: 'left', ArrowRight: 'right', d: 'right', D: 'right' };
    if (map[e.key]) { e.preventDefault(); attemptMove(map[e.key]); }
  }

  function attemptMove(direction) {
    if (!mazeData || locked) return false;
    const size = mazeData.size, r = Math.floor(playerCell / size), c = playerCell % size;
    const target = direction === 'up' ? (r > 0 ? playerCell - size : -1)
      : direction === 'down' ? (r < size - 1 ? playerCell + size : -1)
      : direction === 'left' ? (c > 0 ? playerCell - 1 : -1)
      : direction === 'right' ? (c < size - 1 ? playerCell + 1 : -1) : -1;
    if (target < 0) { AudioService.play('bump'); return false; }
    const ok = moveTo(target);
    if (!ok) AudioService.play('bump');
    return ok;
  }

  function onCanvasClick(e) {
    if (!mazeData || locked) return;
    const rect = canvas.getBoundingClientRect();
    const x = (e.clientX - rect.left) * (dim / rect.width), y = (e.clientY - rect.top) * (dim / rect.height);
    const cell = dim / mazeData.size;
    const c = Math.floor(x / cell), r = Math.floor(y / cell);
    if (c < 0 || r < 0 || c >= mazeData.size || r >= mazeData.size) return;
    if (!moveTo(r * mazeData.size + c)) AudioService.play('bump');
  }

  function moveTo(target) {
    if (!canMove(playerCell, target)) return false;
    const missions = mazeData.missionCells || [];
    const idx = missions.indexOf(target);
    if (idx > nextMissionIndex && !completed.has(target)) return false;
    if (target === mazeData.goalCell && nextMissionIndex < missions.length) {
      document.dispatchEvent(new CustomEvent('maze:goalLocked'));
      return false;
    }
    playerCell = target; visited.add(target);
    if (idx === nextMissionIndex && !completed.has(target)) {
      locked = true; AudioService.play('chest');
      document.dispatchEvent(new CustomEvent('maze:missionCell', { detail: { cell: target, index: idx } }));
    } else if (target === mazeData.goalCell) {
      locked = true; AudioService.play('gate');
      document.dispatchEvent(new CustomEvent('maze:goal'));
    } else AudioService.play('step');
    return true;
  }

  function canMove(from, to) {
    if (!mazeData || to < 0 || to >= mazeData.size * mazeData.size) return false;
    const { size, hWalls, vWalls } = mazeData;
    const rf = Math.floor(from / size), cf = from % size, rt = Math.floor(to / size), ct = to % size;
    if (rf === rt && Math.abs(cf - ct) === 1) return !vWalls[rf][Math.min(cf, ct)];
    if (cf === ct && Math.abs(rf - rt) === 1) return !hWalls[Math.min(rf, rt)][cf];
    return false;
  }

  function markMissionDone(cell) {
    completed.add(cell); nextMissionIndex++; locked = true; burst(cell);
  }

  return {
    init, load, stop, markMissionDone, canMove, attemptMove, burst,
    unlock: () => { locked = false; },
    getPlayerCell: () => playerCell,
    getGoalCell: () => (mazeData ? mazeData.goalCell : 0),
    setSkin: e => { skin = e || '🦊'; },
    resize: () => { if (mazeData) resize(); }
  };
})();
