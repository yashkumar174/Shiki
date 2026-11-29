import React from "react";
import { random } from "remotion";

// Four hand-made pattern papers for the press-conference carousel, all drawn in SVG
// (no stock images): grid notebook with star stickers, chalk clouds on blue,
// felt stars on blue, and painted sardines on cream. Each fills its parent box.

type BgProps = { w: number; h: number; seed?: string };

const rnd = (seed: string, i: number) => random(`${seed}-${i}`);

/** 5-point (or n-point) star path centred at 0,0. */
const starPath = (r: number, inner: number, points = 5, wobble = 0, seed = "s") => {
  const pts: string[] = [];
  for (let i = 0; i < points * 2; i++) {
    const a = (Math.PI * i) / points - Math.PI / 2;
    const base = i % 2 === 0 ? r : r * inner;
    const rr = base * (1 + (rnd(seed, i) - 0.5) * wobble);
    pts.push(`${(Math.cos(a) * rr).toFixed(2)},${(Math.sin(a) * rr).toFixed(2)}`);
  }
  return `M${pts.join("L")}Z`;
};

/** Rounded 5-point star for stickers (quadratic joins). */
const puffyStar = (r: number) => {
  const inner = r * 0.5;
  const pts: [number, number][] = [];
  for (let i = 0; i < 10; i++) {
    const a = (Math.PI * i) / 5 - Math.PI / 2;
    const rr = i % 2 === 0 ? r : inner;
    pts.push([Math.cos(a) * rr, Math.sin(a) * rr]);
  }
  let d = "";
  for (let i = 0; i < 10; i++) {
    const p = pts[i];
    const n = pts[(i + 1) % 10];
    const mx = (p[0] + n[0]) / 2;
    const my = (p[1] + n[1]) / 2;
    if (i === 0) d += `M${mx.toFixed(1)},${my.toFixed(1)}`;
    else d += `Q${p[0].toFixed(1)},${p[1].toFixed(1)} ${mx.toFixed(1)},${my.toFixed(1)}`;
  }
  const p0 = pts[0];
  const m0 = [(p0[0] + pts[1][0]) / 2, (p0[1] + pts[1][1]) / 2];
  d += `Q${p0[0].toFixed(1)},${p0[1].toFixed(1)} ${m0[0].toFixed(1)},${m0[1].toFixed(1)}Z`;
  return d;
};

/** Scatter points on a jittered grid so nothing clumps. */
const scatter = (w: number, h: number, cell: number, seed: string) => {
  const out: { x: number; y: number; i: number }[] = [];
  let i = 0;
  for (let y = -cell / 2; y < h + cell; y += cell) {
    for (let x = -cell / 2; x < w + cell; x += cell) {
      out.push({
        x: x + rnd(seed, i * 3) * cell * 0.85,
        y: y + rnd(seed, i * 3 + 1) * cell * 0.85,
        i,
      });
      i++;
    }
  }
  return out;
};

// ───────────────────────── grid notebook + star stickers ─────────────────────────

export const GridStars: React.FC<BgProps> = ({ w, h, seed = "grid" }) => {
  const id = `g-${seed}`;
  const stickers = scatter(w, h, 128, seed);
  const solid = ["#FFC21A", "#FF5A2E", "#2ED3F5", "#B6F23A"];
  return (
    <svg width={w} height={h} viewBox={`0 0 ${w} ${h}`} style={{ position: "absolute", inset: 0 }}>
      <defs>
        <pattern id={`${id}-grid`} width={34} height={34} patternUnits="userSpaceOnUse">
          <path d="M34 0H0V34" fill="none" stroke="#8C8490" strokeOpacity={0.45} strokeWidth={1.2} />
        </pattern>
        {/* crumple: low-frequency noise lit from the top-left */}
        <filter id={`${id}-crumple`} x="0" y="0" width="100%" height="100%">
          <feTurbulence type="fractalNoise" baseFrequency="0.0045 0.007" numOctaves={6} seed={7} result="n" />
          <feDiffuseLighting in="n" surfaceScale={9} diffuseConstant={1.25} lightingColor="#ffffff" result="lit">
            <feDistantLight azimuth={225} elevation={48} />
          </feDiffuseLighting>
        </filter>
        <filter id={`${id}-warp`}>
          <feTurbulence type="fractalNoise" baseFrequency="0.006" numOctaves={3} seed={7} />
          <feDisplacementMap in="SourceGraphic" scale={14} />
        </filter>
        <linearGradient id={`${id}-holo`} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#FF8CC6" />
          <stop offset="0.3" stopColor="#9DB0FF" />
          <stop offset="0.5" stopColor="#F4F2FF" />
          <stop offset="0.72" stopColor="#8EEBD8" />
          <stop offset="1" stopColor="#C98BFF" />
        </linearGradient>
        <linearGradient id={`${id}-shine`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#fff" stopOpacity={0.55} />
          <stop offset="0.5" stopColor="#fff" stopOpacity={0} />
        </linearGradient>
        <filter id={`${id}-shadow`} x="-30%" y="-30%" width="160%" height="160%">
          <feDropShadow dx={2} dy={4} stdDeviation={3} floodColor="#3A2E2A" floodOpacity={0.28} />
        </filter>
      </defs>
      <rect width={w} height={h} fill="#FBFAF8" />
      <rect width={w} height={h} fill={`url(#${id}-grid)`} filter={`url(#${id}-warp)`} />
      <rect width={w} height={h} filter={`url(#${id}-crumple)`} style={{ mixBlendMode: "multiply" }} opacity={0.5} />
      {stickers.map(({ x, y, i }) => {
        const r = 26 + rnd(seed, i * 7) * 16;
        const holo = rnd(seed, i * 5) < 0.42;
        const fill = holo ? `url(#${id}-holo)` : solid[Math.floor(rnd(seed, i * 11) * solid.length)];
        const rot = rnd(seed, i * 13) * 72;
        return (
          <g key={i} transform={`translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${rot.toFixed(1)})`} filter={`url(#${id}-shadow)`}>
            <path d={puffyStar(r)} fill={fill} stroke={holo ? "#ffffff" : "none"} strokeWidth={holo ? 2 : 0} />
            <path d={puffyStar(r)} fill={`url(#${id}-shine)`} />
          </g>
        );
      })}
    </svg>
  );
};

// ───────────────────────── chalk clouds on blue ─────────────────────────

const cloudBlobs = (cx: number, cy: number, s: number, seed: string) => {
  // a cloud is a row of overlapping circles with a flat-ish base
  const n = 4 + Math.floor(rnd(seed, 1) * 3);
  const out: { x: number; y: number; r: number }[] = [];
  for (let k = 0; k < n; k++) {
    const t = n === 1 ? 0.5 : k / (n - 1);
    const x = cx + (t - 0.5) * s * 2.1;
    const bump = Math.sin(t * Math.PI);
    const r = s * (0.42 + 0.36 * bump) * (0.85 + rnd(seed, k + 5) * 0.3);
    out.push({ x, y: cy - bump * s * 0.25, r });
  }
  out.push({ x: cx, y: cy + s * 0.15, r: s * 0.6 });
  return out;
};

const flower = (cx: number, cy: number, s: number) => [
  { x: cx - s * 0.42, y: cy, r: s * 0.48 },
  { x: cx + s * 0.42, y: cy, r: s * 0.48 },
  { x: cx, y: cy - s * 0.42, r: s * 0.48 },
  { x: cx, y: cy + s * 0.42, r: s * 0.48 },
];

export const ChalkClouds: React.FC<BgProps> = ({ w, h, seed = "cloud" }) => {
  const id = `c-${seed}`;
  const shapes: { x: number; y: number; r: number }[][] = [];
  const cells = scatter(w, h, 330, seed);
  cells.forEach(({ x, y, i }) => {
    const small = rnd(seed, i * 17) < 0.35;
    if (small) shapes.push(flower(x, y, 48 + rnd(seed, i) * 22));
    else shapes.push(cloudBlobs(x, y, 95 + rnd(seed, i * 19) * 60, `${seed}${i}`));
  });
  return (
    <svg width={w} height={h} viewBox={`0 0 ${w} ${h}`} style={{ position: "absolute", inset: 0 }}>
      <defs>
        <filter id={`${id}-chalk`} x="-10%" y="-10%" width="120%" height="120%">
          <feTurbulence type="fractalNoise" baseFrequency="0.09" numOctaves={3} seed={3} result="n" />
          <feDisplacementMap in="SourceGraphic" in2="n" scale={12} result="d" />
          <feTurbulence type="fractalNoise" baseFrequency="0.9" numOctaves={2} seed={9} result="grain" />
          <feColorMatrix in="grain" type="matrix"
            values="0 0 0 0 1  0 0 0 0 1  0 0 0 0 1  0 0 0 -1.5 1.95" result="mask" />
          <feComposite in="d" in2="mask" operator="in" />
        </filter>
        <filter id={`${id}-paper`} x="0" y="0" width="100%" height="100%">
          <feTurbulence type="fractalNoise" baseFrequency="0.7" numOctaves={2} seed={4} />
          <feColorMatrix type="matrix" values="0 0 0 0 0.1  0 0 0 0 0.2  0 0 0 0 0.35  0 0 0 0.35 0" />
        </filter>
        <radialGradient id={`${id}-wash`} cx="0.5" cy="0.45" r="0.8">
          <stop offset="0" stopColor="#8DB9E2" />
          <stop offset="1" stopColor="#74A3D2" />
        </radialGradient>
      </defs>
      <rect width={w} height={h} fill={`url(#${id}-wash)`} />
      <rect width={w} height={h} filter={`url(#${id}-paper)`} opacity={0.5} />
      <g filter={`url(#${id}-chalk)`}>
        {shapes.map((blobs, k) => (
          <g key={k} fill="#FBFDFF">
            {blobs.map((b, j) => (
              <circle key={j} cx={b.x} cy={b.y} r={b.r} />
            ))}
          </g>
        ))}
      </g>
    </svg>
  );
};

// ───────────────────────── felt stars on blue ─────────────────────────

export const FeltStars: React.FC<BgProps> = ({ w, h, seed = "felt" }) => {
  const id = `f-${seed}`;
  const stars = scatter(w, h, 230, seed);
  return (
    <svg width={w} height={h} viewBox={`0 0 ${w} ${h}`} style={{ position: "absolute", inset: 0 }}>
      <defs>
        <filter id={`${id}-felt`} x="0" y="0" width="100%" height="100%">
          <feTurbulence type="fractalNoise" baseFrequency="0.55" numOctaves={3} seed={2} />
          <feColorMatrix type="matrix" values="0 0 0 0 0.05  0 0 0 0 0.15  0 0 0 0 0.35  0 0 0 0.55 0" />
        </filter>
        <filter id={`${id}-fibre`} x="0" y="0" width="100%" height="100%">
          <feTurbulence type="fractalNoise" baseFrequency="0.015" numOctaves={3} seed={6} />
          <feColorMatrix type="matrix" values="0 0 0 0 0.6  0 0 0 0 0.8  0 0 0 0 1  0 0 0 0.22 0" />
        </filter>
        <filter id={`${id}-edge`} x="-20%" y="-20%" width="140%" height="140%">
          <feTurbulence type="fractalNoise" baseFrequency="0.6" numOctaves={2} seed={5} result="n" />
          <feDisplacementMap in="SourceGraphic" in2="n" scale={4} result="d" />
          <feTurbulence type="fractalNoise" baseFrequency="0.8" numOctaves={2} seed={8} result="g" />
          <feColorMatrix in="g" type="matrix" values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 0.25 0" result="ga" />
          <feComposite in="ga" in2="d" operator="in" result="gin" />
          <feMerge>
            <feMergeNode in="d" />
            <feMergeNode in="gin" />
          </feMerge>
        </filter>
      </defs>
      <rect width={w} height={h} fill="#2F7FCB" />
      <rect width={w} height={h} filter={`url(#${id}-fibre)`} />
      <rect width={w} height={h} filter={`url(#${id}-felt)`} />
      <g filter={`url(#${id}-edge)`}>
        {stars.map(({ x, y, i }) => {
          const big = rnd(seed, i * 3) < 0.4;
          const r = big ? 70 + rnd(seed, i) * 26 : 26 + rnd(seed, i) * 18;
          const pts = rnd(seed, i * 7) < 0.5 ? 8 : 7;
          const col = rnd(seed, i * 9) < 0.35 ? "#F7A93B" : "#FFD23F";
          return (
            <path
              key={i}
              d={starPath(r, 0.45, pts, 0.28, `${seed}${i}`)}
              transform={`translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${(rnd(seed, i * 5) * 40).toFixed(1)})`}
              fill={col}
            />
          );
        })}
      </g>
    </svg>
  );
};

// ───────────────────────── painted sardines on cream ─────────────────────────

const Fish: React.FC<{ id: string; flip?: boolean }> = ({ id }) => (
  <g>
    {/* tail */}
    <path d="M96 0 L128 -18 Q122 0 128 18 Z" fill="#5B7FA8" />
    {/* body */}
    <path d="M-92 2 Q-80 -22 -30 -24 Q40 -24 98 -2 Q40 20 -30 20 Q-80 20 -92 2 Z" fill={`url(#${id}-body)`} />
    {/* back stripe and belly shine */}
    <path d="M-70 -14 Q0 -26 92 -4" fill="none" stroke="#2F4F7A" strokeWidth={5} strokeLinecap="round" opacity={0.75} />
    <path d="M-60 9 Q0 16 80 3" fill="none" stroke="#FFFFFF" strokeWidth={4} strokeLinecap="round" opacity={0.8} />
    {/* gill and fins */}
    <path d="M-60 -16 Q-52 0 -60 15" fill="none" stroke="#2F4F7A" strokeWidth={2.4} opacity={0.6} />
    <path d="M10 -22 L28 -32 L40 -22 Z" fill="#7C9CC2" />
    {/* eye */}
    <circle cx={-76} cy={-2} r={5.5} fill="#F6F3EA" />
    <circle cx={-76} cy={-2} r={3} fill="#1F2D44" />
  </g>
);

export const Sardines: React.FC<BgProps> = ({ w, h, seed = "fish" }) => {
  const id = `s-${seed}`;
  const rowH = 96;
  const colW = 360;
  const fish: { x: number; y: number; i: number }[] = [];
  let i = 0;
  for (let y = 20, row = 0; y < h + rowH; y += rowH, row++) {
    for (let x = -200 + (row % 2) * (colW / 2); x < w + colW; x += colW) {
      fish.push({ x: x + (rnd(seed, i) - 0.5) * 30, y: y + (rnd(seed, i + 99) - 0.5) * 14, i });
      i++;
    }
  }
  return (
    <svg width={w} height={h} viewBox={`0 0 ${w} ${h}`} style={{ position: "absolute", inset: 0 }}>
      <defs>
        <linearGradient id={`${id}-body`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#3D6696" />
          <stop offset="0.45" stopColor="#9DB7D6" />
          <stop offset="0.7" stopColor="#E4ECF5" />
          <stop offset="1" stopColor="#B9CBE0" />
        </linearGradient>
        <filter id={`${id}-paint`} x="-10%" y="-20%" width="120%" height="140%">
          <feTurbulence type="fractalNoise" baseFrequency="0.05" numOctaves={3} seed={11} result="n" />
          <feDisplacementMap in="SourceGraphic" in2="n" scale={6} />
        </filter>
        <filter id={`${id}-paper`} x="0" y="0" width="100%" height="100%">
          <feTurbulence type="fractalNoise" baseFrequency="0.8" numOctaves={2} seed={1} />
          <feColorMatrix type="matrix" values="0 0 0 0 0.6  0 0 0 0 0.55  0 0 0 0 0.4  0 0 0 0.12 0" />
        </filter>
      </defs>
      <rect width={w} height={h} fill="#FFFCEF" />
      <rect width={w} height={h} filter={`url(#${id}-paper)`} />
      <g filter={`url(#${id}-paint)`}>
        {fish.map(({ x, y, i: k }) => (
          <g key={k} transform={`translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${(-4 + rnd(seed, k * 3) * 8).toFixed(1)}) scale(${(1.15 + rnd(seed, k * 5) * 0.2).toFixed(2)})`}>
            <Fish id={id} />
          </g>
        ))}
      </g>
    </svg>
  );
};
