import React from "react";
import { AbsoluteFill, Easing, Img, interpolate, random, spring, staticFile, useCurrentFrame } from "remotion";
import { fun, night, ui } from "../carousel/parts";

// Paper-diorama kit for the Shiki reel. The look follows the cardstock-diorama rules:
// stacked sheets of matte card with cut edges and soft contact shadows, things change
// by folding, flipping and peeling (never crossfades), words are cut-paper letters,
// scenes join with flat "paper wipes". Palette is the carousel's pastel.

export const W = 1080;
export const H = 1920;
export const FPS = 30;

export const C = {
  sky: "#8DB9E2",
  skyDeep: "#6E9DCB",
  skyPale: "#C4DCF1",
  cream: "#FFF7E6",
  creamDeep: "#F0E2C6",
  pink: "#E0157A",
  pinkSoft: "#F7A8CB",
  pinkPale: "#FBD3E4",
  ink: "#16161C",
  yellow: "#FFD23F",
  white: "#FFFDF8",
};

export { fun, ui, night };

const outQuint = Easing.bezier(0.23, 1, 0.32, 1);
const inOut = Easing.bezier(0.645, 0.045, 0.355, 1);

/** Eased 0..1 between frames a and b (clamped). */
export const ease = (f: number, a: number, b: number, from = 0, to = 1, e = outQuint) =>
  interpolate(f, [a, b], [from, to], { extrapolateLeft: "clamp", extrapolateRight: "clamp", easing: e });
export const easeIO = (f: number, a: number, b: number, from = 0, to = 1) => ease(f, a, b, from, to, inOut);

/** Springy 0..1 (with a little overshoot) starting at frame `at`. */
export const pop = (f: number, at: number, stiff = 170, damp = 12) =>
  spring({ frame: f - at, fps: FPS, config: { damping: damp, stiffness: stiff, mass: 0.7 } });

/** Matte card shadow for a sheet lifted `d` px off the one below it. */
export const lift = (d: number) =>
  `0 ${Math.max(1, d * 0.15)}px 0 rgba(30,25,45,0.10), 0 ${d}px ${d * 1.5}px rgba(40,30,60,0.22), inset 0 1.5px 0 rgba(255,255,255,0.55), inset 0 -2px 0 rgba(0,0,0,0.05)`;

type Box = { x: number; y: number; w: number; h: number };

/**
 * A sheet of card. `fold` 0..1 stands it up like a pop-up page (hinged on its bottom
 * edge); `flip` 0..1 turns it over on its horizontal middle.
 */
export const Card: React.FC<
  Box & {
    color: string;
    r?: number;
    d?: number;
    fold?: number;
    origin?: string;
    rot?: number;
    z?: number;
    style?: React.CSSProperties;
    children?: React.ReactNode;
  }
> = ({ x, y, w, h, color, r = 14, d = 10, fold = 1, origin = "50% 100%", rot = 0, z, style, children }) => (
  <div
    style={{
      position: "absolute", left: x, top: y, width: w, height: h, zIndex: z,
      background: color, borderRadius: r, boxShadow: lift(d * Math.max(0.15, fold)),
      transform: `rotate(${rot}deg) rotateX(${(1 - fold) * 88}deg)`, transformOrigin: origin,
      opacity: fold < 0.02 ? 0 : 1, backfaceVisibility: "hidden", ...style,
    }}
  >
    {children}
  </div>
);

/** Positions a child box absolutely. */
export const At: React.FC<Partial<Box> & { z?: number; style?: React.CSSProperties; children: React.ReactNode }> = ({ x = 0, y = 0, w, h, z, style, children }) => (
  <div style={{ position: "absolute", left: x, top: y, width: w, height: h, zIndex: z, ...style }}>{children}</div>
);

/** Die-cut paper edge for cut-outs: a cream outline plus a soft contact shadow. */
export const dieCut = (edge = 6, color = C.cream) =>
  `drop-shadow(${edge}px 0 0 ${color}) drop-shadow(-${edge}px 0 0 ${color}) drop-shadow(0 ${edge}px 0 ${color}) drop-shadow(0 -${edge}px 0 ${color}) drop-shadow(0 16px 14px rgba(40,30,60,0.32))`;

/** One of the carousel cats, as a die-cut cardstock figure. */
export const PaperCat: React.FC<{ src: string; x: number; y: number; w: number; rot?: number; origin?: string; z?: number; flip?: boolean }> = ({ src, x, y, w, rot = 0, origin = "50% 100%", z, flip }) => (
  <div style={{ position: "absolute", left: x, top: y, width: w, zIndex: z, transform: `rotate(${rot}deg)`, transformOrigin: origin }}>
    <Img src={staticFile(`carousel/cats/${src}.png`)} style={{ width: "100%", display: "block", filter: dieCut(), transform: flip ? "scaleX(-1)" : undefined }} />
  </div>
);

/**
 * Cut-paper words: each letter is a little card that stands up (pops) in turn and,
 * after `out`, folds back down one by one.
 */
export const CutWords: React.FC<{
  text: string;
  x?: number;
  y: number;
  w?: number;
  size?: number;
  color?: string;
  edge?: string;
  at: number;
  out?: number;
  align?: "center" | "left";
  font?: string;
  weight?: number;
  stagger?: number;
}> = ({ text, x = 0, y, w = W, size = 120, color = C.pink, edge = C.cream, at, out, align = "center", font = fun, weight = 900, stagger = 1.6 }) => {
  const f = useCurrentFrame();
  const letters = Array.from(text);
  return (
    <div style={{ position: "absolute", left: x, top: y, width: w, textAlign: align, zIndex: 60, perspective: 900 }}>
      <div style={{ display: "inline-block", whiteSpace: "nowrap", fontFamily: font, fontWeight: weight, fontSize: size, lineHeight: 1, letterSpacing: -1 }}>
        {letters.map((ch, i) => {
          const p = pop(f, at + i * stagger, 200, 11);
          const q = out === undefined ? 0 : ease(f, out + i * 0.8, out + i * 0.8 + 6, 0, 1, Easing.in(Easing.cubic));
          const rx = (1 - Math.min(p, 1.2)) * 90 + q * -95;
          const vis = p > 0.03 && q < 0.98;
          if (ch === " ") return <span key={i} style={{ display: "inline-block", width: size * 0.28 }} />;
          return (
            <span
              key={i}
              style={{
                position: "relative", display: "inline-block", opacity: vis ? 1 : 0,
                transform: `rotateX(${rx}deg) rotate(${(random(`${text}${i}`) - 0.5) * 6}deg)`, transformOrigin: "50% 90%",
                filter: "drop-shadow(0 5px 0 rgba(22,22,28,0.16)) drop-shadow(0 10px 10px rgba(40,30,60,0.22))",
              }}
            >
              <span style={{ position: "absolute", left: 0, top: 0, color: edge, WebkitTextStroke: `${Math.round(size * 0.16)}px ${edge}` }}>{ch}</span>
              <span style={{ position: "relative", color }}>{ch}</span>
            </span>
          );
        })}
      </div>
    </div>
  );
};

/** Paper arrow cursor. */
export const Cursor: React.FC<{ x: number; y: number; s?: number; press?: number }> = ({ x, y, s = 1, press = 0 }) => (
  <div style={{ position: "absolute", left: x, top: y, zIndex: 80, transform: `scale(${s * (1 - press * 0.12)})`, transformOrigin: "0 0", filter: dieCut(5) }}>
    <svg width={64} height={84} viewBox="0 0 16 21">
      <path d="M1 1 L1 17 L5 13.5 L8 20 L11 18.6 L8 12.4 L13.2 12.4 Z" fill={C.ink} />
    </svg>
  </div>
);

/** A click: a punched ring of paper dots spreading out. */
export const Click: React.FC<{ x: number; y: number; at: number }> = ({ x, y, at }) => {
  const f = useCurrentFrame();
  const t = ease(f, at, at + 10);
  if (f < at || f > at + 12) return null;
  return (
    <>
      {Array.from({ length: 8 }, (_, i) => {
        const a = (i / 8) * Math.PI * 2;
        const r = 18 + t * 46;
        return <div key={i} style={{ position: "absolute", left: x + Math.cos(a) * r - 7, top: y + Math.sin(a) * r - 7, width: 14, height: 14, borderRadius: 99, background: i % 2 ? C.pink : C.yellow, zIndex: 85, transform: `scale(${1 - t * 0.6})` }} />;
      })}
    </>
  );
};

/** Punched paper confetti falling from `at`. */
export const Confetti: React.FC<{ at: number; n?: number; seed?: string }> = ({ at, n = 40, seed = "c" }) => {
  const f = useCurrentFrame();
  if (f < at) return null;
  const t = f - at;
  const cols = [C.pink, C.yellow, C.sky, C.cream, C.pinkSoft];
  return (
    <>
      {Array.from({ length: n }, (_, i) => {
        const x0 = random(`${seed}x${i}`) * W;
        const sp = 7 + random(`${seed}s${i}`) * 9;
        const y = -60 + t * sp - random(`${seed}d${i}`) * 500;
        const sway = Math.sin((t + i * 7) / 9) * 30;
        const shape = i % 3;
        return (
          <div key={i} style={{
            position: "absolute", left: x0 + sway, top: y, zIndex: 90, width: shape === 1 ? 26 : 20, height: shape === 1 ? 12 : 20,
            borderRadius: shape === 0 ? 99 : 3, background: cols[i % cols.length],
            transform: `rotate(${t * 9 + i * 40}deg)`, boxShadow: "0 4px 4px rgba(40,30,60,0.2)",
          }} />
        );
      })}
    </>
  );
};

/** Stacked wavy paper bands (hills, sea, sky layers), with a gentle parallax drift. */
export const Bands: React.FC<{ colors: string[]; top: number; gap?: number; amp?: number; drift?: number; seed?: string }> = ({ colors, top, gap = 90, amp = 26, drift = 0, seed = "b" }) => {
  const f = useCurrentFrame();
  return (
    <>
      {colors.map((col, i) => {
        const y0 = top + i * gap;
        const ph = random(`${seed}${i}`) * 6;
        const shift = (drift * f * (i + 1)) % 400;
        const pts: string[] = [];
        for (let x = -400; x <= W + 400; x += 40) {
          const y = Math.sin(x / 160 + ph) * amp + Math.sin(x / 63 + ph * 2) * amp * 0.25;
          pts.push(`${x},${y.toFixed(1)}`);
        }
        return (
          <svg key={i} width={W + 800} height={H} viewBox={`-400 -${amp * 2} ${W + 800} ${H}`} style={{ position: "absolute", left: -400 + shift - 200, top: y0 - amp * 2, zIndex: 2 + i, filter: "drop-shadow(0 -6px 8px rgba(40,30,60,0.16))" }}>
            <path d={`M${pts.join(" L")} L${W + 400},${H} L-400,${H} Z`} fill={col} />
          </svg>
        );
      })}
    </>
  );
};

/** A flat cut-paper cloud. */
export const Cloud: React.FC<{ x: number; y: number; s?: number; color?: string; z?: number }> = ({ x, y, s = 1, color = C.cream, z = 3 }) => (
  <svg width={250 * s} height={150 * s} viewBox="0 0 250 150" style={{ position: "absolute", left: x, top: y, zIndex: z, filter: "drop-shadow(0 8px 8px rgba(40,50,90,0.2))" }}>
    <path d="M40 130 Q8 130 10 100 Q12 72 44 74 Q46 34 88 34 Q112 6 148 24 Q186 18 196 56 Q236 58 238 96 Q240 130 204 130 Z" fill={color} />
  </svg>
);

/** The little sunset photo that travels through the reel (made up, no real place). */
export const Photo: React.FC<{ w: number; style?: React.CSSProperties }> = ({ w, style }) => (
  <div style={{ width: w, height: w, background: C.white, padding: w * 0.06, borderRadius: 6, boxShadow: lift(14), ...style }}>
    <div style={{ width: "100%", height: "100%", position: "relative", overflow: "hidden", background: `linear-gradient(180deg, ${C.pinkSoft} 0%, #FFC58A 48%, ${C.sky} 49%, ${C.skyDeep} 100%)` }}>
      <div style={{ position: "absolute", left: "50%", top: "47%", width: w * 0.26, height: w * 0.26, marginLeft: -w * 0.13, marginTop: -w * 0.13, borderRadius: 999, background: C.yellow }} />
      <div style={{ position: "absolute", left: 0, right: 0, top: "49%", bottom: 0, background: C.skyDeep }} />
      <div style={{ position: "absolute", left: "12%", right: "12%", top: "58%", height: w * 0.025, background: C.skyPale, borderRadius: 9 }} />
      <div style={{ position: "absolute", left: "24%", right: "24%", top: "68%", height: w * 0.025, background: C.skyPale, borderRadius: 9 }} />
    </div>
  </div>
);

/** Full-frame paper grain and a light vignette over everything. */
export const PaperFinish: React.FC = () => (
  <AbsoluteFill style={{ zIndex: 500, pointerEvents: "none" }}>
    <svg width={W} height={H} style={{ position: "absolute", inset: 0, mixBlendMode: "multiply", opacity: 0.16 }}>
      <filter id="grain">
        <feTurbulence type="fractalNoise" baseFrequency="0.85" numOctaves={2} seed={4} />
        <feColorMatrix type="matrix" values="0 0 0 0 0.55  0 0 0 0 0.5  0 0 0 0 0.45  0 0 0 1 0" />
      </filter>
      <rect width={W} height={H} filter="url(#grain)" />
    </svg>
    <div style={{ position: "absolute", inset: 0, background: "radial-gradient(ellipse at 50% 45%, rgba(0,0,0,0) 55%, rgba(30,20,40,0.22) 100%)" }} />
  </AbsoluteFill>
);

// ───────────── paper wipes ─────────────

const torn = (seed: string, vertical: boolean) => {
  // jagged leading and trailing edges for a sheet 1 unit long (in %)
  const pts: string[] = [];
  const n = 26;
  for (let i = 0; i <= n; i++) {
    const t = (i / n) * 100;
    const j = 1.2 + random(`${seed}a${i}`) * 1.6;
    pts.push(vertical ? `${t}% ${j}%` : `${j}% ${t}%`);
  }
  for (let i = n; i >= 0; i--) {
    const t = (i / n) * 100;
    const j = 98.8 - random(`${seed}b${i}`) * 1.6;
    pts.push(vertical ? `${t}% ${j}%` : `${j}% ${t}%`);
  }
  if (vertical) return `polygon(${pts.join(",")})`;
  return `polygon(${pts.join(",")})`;
};

/**
 * A paper wipe centred on frame `at` (the cut). "slide": a sheet sweeps across right
 * to left; "up": it sweeps bottom to top; "rush": the camera rushes into a sheet that
 * grows from the middle, which then drops away.
 */
export const Wipe: React.FC<{ at: number; kind: "slide" | "up" | "rush"; color: string; len?: number }> = ({ at, kind, color, len = 9 }) => {
  const f = useCurrentFrame();
  if (f < (kind === "rush" ? at - len + 2 : at - len - 1) || f > at + len + 1) return null;
  const shadow = "drop-shadow(0 0 22px rgba(40,30,60,0.35))";
  if (kind === "slide" || kind === "up") {
    const vertical = kind === "up";
    const L = (vertical ? H : W) * 1.7;
    const span = vertical ? H : W;
    const p = easeIO(f, at - len, at + len, span, -L);
    return (
      <div style={{
        position: "absolute", zIndex: 400, filter: shadow,
        left: vertical ? -20 : p, top: vertical ? p : -20,
        width: vertical ? W + 40 : L, height: vertical ? L : H + 40,
      }}>
        <div style={{ width: "100%", height: "100%", background: color, clipPath: torn(`${at}`, vertical) }} />
      </div>
    );
  }
  // rush: grow to cover by the cut, then the sheet falls away downward
  const s = ease(f, at - len, at, 0.22, 1.08, Easing.in(Easing.cubic));
  const drop = ease(f, at + 1, at + len, 0, H * 1.1, Easing.in(Easing.cubic));
  return (
    <div style={{ position: "absolute", left: 0, top: 0, width: W, height: H, zIndex: 400, filter: shadow, transform: `translateY(${drop}px) scale(${s}) rotate(${(1 - s) * 8}deg)`, transformOrigin: "50% 50%" }}>
      <div style={{ width: "100%", height: "100%", background: color, borderRadius: (1 - s) * 60 + 6 }} />
    </div>
  );
};

/** Slow camera push for a scene (never fully still). */
export const Camera: React.FC<{ len: number; from?: number; to?: number; y?: number; children: React.ReactNode; bg: string }> = ({ len, from = 1, to = 1.06, y = 0, children, bg }) => {
  const f = useCurrentFrame();
  const s = interpolate(f, [0, len], [from, to]);
  return (
    <AbsoluteFill style={{ background: bg, overflow: "hidden" }}>
      <AbsoluteFill style={{ transform: `translateY(${y * (f / len)}px) scale(${s})`, transformOrigin: "50% 55%", perspective: 1600 }}>{children}</AbsoluteFill>
    </AbsoluteFill>
  );
};

/** Small cut-paper label (tags, captions inside the set). */
export const Tag: React.FC<{ children: React.ReactNode; color?: string; text?: string; size?: number; style?: React.CSSProperties }> = ({ children, color = C.cream, text = C.ink, size = 34, style }) => (
  <div style={{ display: "inline-block", background: color, color: text, fontFamily: fun, fontWeight: 800, fontSize: size, lineHeight: 1.05, padding: `${size * 0.32}px ${size * 0.55}px ${size * 0.38}px`, borderRadius: 14, boxShadow: lift(10), whiteSpace: "nowrap", ...style }}>
    {children}
  </div>
);
