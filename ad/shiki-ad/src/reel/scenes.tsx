import React from "react";
import { Easing, interpolate, random, useCurrentFrame } from "remotion";
import {
  At, Bands, C, Camera, Card, Click, Cloud, Confetti, Cursor, CutWords, H, PaperCat, Photo, Tag, W,
  ease, fun, lift, night, pop, ui,
} from "./kit";
import { pixel } from "../carousel/parts";

// The eight beats of the paper-diorama reel. Frame numbers are local to each scene.

/** Paper monitor: cream bezel, a screen, a stand. */
const Monitor: React.FC<{ x: number; y: number; w: number; h: number; fold?: number; screen?: string; children?: React.ReactNode; z?: number }> = ({ x, y, w, h, fold = 1, screen = C.skyPale, children, z = 10 }) => (
  <div style={{ position: "absolute", left: x, top: y, width: w, height: h + h * 0.26, zIndex: z, transform: `rotateX(${(1 - fold) * 88}deg)`, transformOrigin: "50% 100%", opacity: fold < 0.02 ? 0 : 1 }}>
    {/* stand */}
    <div style={{ position: "absolute", left: w * 0.42, top: h - 10, width: w * 0.16, height: h * 0.2, background: C.creamDeep, boxShadow: lift(6) }} />
    <div style={{ position: "absolute", left: w * 0.3, top: h + h * 0.17, width: w * 0.4, height: h * 0.07, background: C.creamDeep, borderRadius: 10, boxShadow: lift(8) }} />
    {/* bezel and screen */}
    <div style={{ position: "absolute", left: 0, top: 0, width: w, height: h, background: C.cream, borderRadius: 26, boxShadow: lift(16) }}>
      <div style={{ position: "absolute", left: w * 0.045, top: w * 0.045, right: w * 0.045, bottom: w * 0.07, background: screen, borderRadius: 12, overflow: "hidden", boxShadow: "inset 0 3px 6px rgba(40,30,60,0.18)" }}>
        {children}
      </div>
    </div>
  </div>
);

const Plant: React.FC<{ x: number; y: number; fold: number }> = ({ x, y, fold }) => (
  <div style={{ position: "absolute", left: x, top: y, width: 130, height: 220, zIndex: 12, transform: `rotateX(${(1 - fold) * 88}deg)`, transformOrigin: "50% 100%", opacity: fold < 0.02 ? 0 : 1 }}>
    {[[-30, -18, C.sky], [10, 0, "#7FC7A4"], [48, 16, C.sky]].map(([dx, r, col], i) => (
      <div key={i} style={{ position: "absolute", left: 40 + (dx as number), top: 10 + i * 8, width: 46, height: 120, borderRadius: "50% 50% 46% 46%", background: col as string, transform: `rotate(${r}deg)`, transformOrigin: "50% 100%", boxShadow: lift(6) }} />
    ))}
    <div style={{ position: "absolute", left: 20, top: 120, width: 90, height: 100, background: C.pink, borderRadius: "8px 8px 22px 22px", boxShadow: lift(8) }} />
  </div>
);

// ───────── 1 · the pop-up book opens: meet your desktop cat ─────────

export const S1Open: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const wall = pop(f, 2, 120, 13);
  const mon = pop(f, 9, 140, 12);
  const desk = pop(f, 15, 140, 12);
  const plant = pop(f, 21, 150, 11);
  const cat = pop(f, 30, 160, 10);
  return (
    <Camera len={len} bg={C.pinkSoft} from={1.02} to={1.08}>
      {/* the book's open page lying flat */}
      <Card x={60} y={1380} w={960} h={470} color={C.cream} r={18} d={18} />
      <div style={{ position: "absolute", left: 538, top: 1380, width: 4, height: 470, background: "rgba(40,30,60,0.12)", zIndex: 3 }} />
      {/* back wall: a sky arch with clouds and a sun */}
      <Card x={110} y={620} w={860} h={780} color={C.sky} r={430} d={12} fold={Math.min(wall, 1.05)} style={{ borderBottomLeftRadius: 0, borderBottomRightRadius: 0, overflow: "hidden" }}>
        <div style={{ position: "absolute", left: 560, top: 120, width: 140, height: 140, borderRadius: 99, background: C.yellow, boxShadow: lift(6) }} />
        <Cloud x={90 + f * 0.6} y={230} s={0.9} />
        <Cloud x={520 - f * 0.4} y={340} s={0.7} />
        <div style={{ position: "absolute", left: -40, right: -40, bottom: -60, height: 220, background: C.skyDeep, borderRadius: "50% 50% 0 0", boxShadow: lift(8) }} />
      </Card>
      <Monitor x={230} y={860} w={620} h={420} fold={Math.min(mon, 1.04)} screen={C.cream} z={14}>
        <div style={{ position: "absolute", inset: 0, background: `linear-gradient(180deg, ${C.skyPale}, ${C.cream})` }} />
        <div style={{ position: "absolute", left: 40, top: 40, width: 220, height: 26, borderRadius: 8, background: C.sky }} />
        <div style={{ position: "absolute", left: 40, top: 90, width: 320, height: 18, borderRadius: 8, background: C.pinkPale }} />
        <div style={{ position: "absolute", left: 40, top: 124, width: 260, height: 18, borderRadius: 8, background: C.pinkPale }} />
      </Monitor>
      {/* the cat pops up from behind the monitor */}
      <div style={{ position: "absolute", left: 0, top: 0, width: W, height: 905, overflow: "hidden", zIndex: 13 }}>
        <PaperCat src="earphones" x={380} y={560 + (1 - Math.min(cat, 1.1)) * 380} w={320} />
      </div>
      <Card x={90} y={1290} w={900} h={110} color={C.pink} r={12} d={14} fold={Math.min(desk, 1.04)} z={16} />
      <Plant x={820} y={1080} fold={Math.min(plant, 1.05)} />
      <CutWords text="meet your" y={250} size={96} color={C.ink} at={36} />
      <CutWords text="desktop cat" y={370} size={150} color={C.pink} at={44} />
    </Camera>
  );
};

// ───────── 2 · writing help: select any text, fixed in place ─────────

const Chip: React.FC<{ on?: boolean; children: React.ReactNode }> = ({ on, children }) => (
  <div style={{ display: "inline-block", fontFamily: ui, fontWeight: 700, fontSize: 26, padding: "10px 18px", borderRadius: 99, background: on ? night.moon : "#1C2435", color: on ? "#06121F" : night.text, border: on ? "none" : `2px solid ${night.line}`, marginRight: 10, marginBottom: 10 }}>{children}</div>
);

export const S2Write: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const inn = pop(f, 2, 140, 13);
  const sel = ease(f, 26, 42);
  // cursor path: in from bottom right, drag across the line, then to the chip
  const cx = f < 26 ? interpolate(f, [8, 26], [900, 150], { extrapolateLeft: "clamp", extrapolateRight: "clamp", easing: Easing.out(Easing.cubic) })
    : f < 46 ? interpolate(f, [26, 42], [150, 830], { extrapolateRight: "clamp", easing: Easing.inOut(Easing.cubic) })
    : interpolate(f, [46, 56], [830, 330], { extrapolateRight: "clamp", easing: Easing.inOut(Easing.cubic) });
  const cy = f < 26 ? interpolate(f, [8, 26], [1500, 860], { extrapolateLeft: "clamp", extrapolateRight: "clamp", easing: Easing.out(Easing.cubic) })
    : f < 46 ? 860 : interpolate(f, [46, 56], [860, 1020], { extrapolateRight: "clamp", easing: Easing.inOut(Easing.cubic) });
  const menu = pop(f, 44, 180, 12);
  const menuGone = ease(f, 62, 70, 0, 1, Easing.in(Easing.cubic));
  const flip = ease(f, 64, 82, 0, 1, Easing.bezier(0.5, 0, 0.3, 1.25));
  const cursorOut = ease(f, 66, 76);
  const press = f >= 57 && f <= 61 ? 1 : 0;
  return (
    <Camera len={len} bg={C.sky} from={1.0} to={1.05}>
      <Bands colors={[C.skyPale, C.cream]} top={1460} gap={120} amp={22} seed="s2" />
      <Monitor x={50} y={560} w={980} h={720} fold={Math.min(inn, 1.03)} screen={C.cream} z={10}>
        {/* a chat window inside the screen */}
        <div style={{ position: "absolute", left: 34, top: 30, right: 34, height: 70, background: C.pinkPale, borderRadius: 12, display: "flex", alignItems: "center", padding: "0 24px", fontFamily: fun, fontWeight: 800, fontSize: 32, color: C.ink, gap: 14 }}>
          <div style={{ width: 34, height: 34, borderRadius: 99, background: C.pink }} /> Chat with Ria
        </div>
        <div style={{ position: "absolute", left: 34, top: 130, width: 520, padding: "16px 22px", background: C.white, borderRadius: 18, fontFamily: ui, fontWeight: 600, fontSize: 28, color: "#5A5664", boxShadow: lift(6) }}>
          did u send the file??
        </div>
      </Monitor>
      {/* the line you typed: a strip of card that flips over to the fixed one */}
      <div style={{ position: "absolute", left: 110, top: 800, width: 860, height: 120, zIndex: 30, perspective: 1200, opacity: inn > 0.6 ? 1 : 0 }}>
        <div style={{ position: "relative", width: "100%", height: "100%", transformStyle: "preserve-3d", transform: `rotateX(${flip * 180}deg)` }}>
          <div style={{ position: "absolute", inset: 0, backfaceVisibility: "hidden", background: C.white, borderRadius: 18, boxShadow: lift(12), display: "flex", alignItems: "center", padding: "0 30px", fontFamily: ui, fontWeight: 600, fontSize: 36, color: C.ink, overflow: "hidden" }}>
            <div style={{ position: "absolute", left: 20, top: 26, height: 68, width: 820 * sel, background: "rgba(224,21,122,0.22)", borderRadius: 8 }} />
            <span style={{ position: "relative" }}>i will send u the file tomorow, sorry for late</span>
          </div>
          <div style={{ position: "absolute", inset: 0, backfaceVisibility: "hidden", transform: "rotateX(180deg)", background: C.yellow, borderRadius: 18, boxShadow: lift(12), display: "flex", alignItems: "center", padding: "0 30px", fontFamily: ui, fontWeight: 700, fontSize: 36, color: C.ink }}>
            I'll send you the file tomorrow. Sorry for the delay.
          </div>
        </div>
      </div>
      {/* Shiki's writing menu (its own dark card), pops under the line */}
      <div style={{ position: "absolute", left: 120, top: 950, width: 760, zIndex: 32, transform: `scale(${Math.min(menu, 1.06) * (1 - menuGone)}) rotate(-1.5deg)`, transformOrigin: "20% 0%", opacity: menu > 0.02 && menuGone < 0.98 ? 1 : 0 }}>
        <div style={{ background: night.card, border: `2px solid ${night.line}`, borderRadius: 24, padding: "20px 22px 12px", boxShadow: lift(18) }}>
          <div style={{ fontFamily: ui, fontWeight: 800, fontSize: 26, color: night.text, marginBottom: 14 }}>Writing help</div>
          <Chip on>✓ Fix spelling and grammar</Chip>
          <Chip>Make it shorter</Chip>
          <Chip>More polite</Chip>
          <Chip>Write a reply</Chip>
        </div>
      </div>
      <Click x={330} y={1030} at={57} />
      {f >= 8 && <Cursor x={cx} y={cy + cursorOut * 900} press={press} />}
      {/* sparks when it lands */}
      {f > 80 && f < 96 && Array.from({ length: 10 }, (_, i) => {
        const t = ease(f, 80, 94);
        const a = (i / 10) * Math.PI * 2;
        return <div key={i} style={{ position: "absolute", zIndex: 40, left: 540 + Math.cos(a) * (440 * t + 60) - 10, top: 860 + Math.sin(a) * (120 * t + 40) - 10, width: 20, height: 20, borderRadius: i % 2 ? 4 : 99, background: i % 2 ? C.pink : C.yellow, transform: `rotate(${i * 30 + f * 8}deg) scale(${1 - t * 0.5})` }} />;
      })}
      <PaperCat src="laptop" x={-30} y={1330} w={470} z={35} />
      <CutWords text="select any text." y={230} size={112} color={C.ink} edge={C.cream} at={6} out={62} />
      <CutWords text="fixed in place." y={230} size={112} color={C.pink} at={74} />
      <CutWords text="in any app" y={370} size={70} color={C.cream} edge={C.pink} at={84} />
    </Camera>
  );
};

// ───────── 3 · iPhone to PC: full quality, no cable ─────────

const PhoneCard: React.FC<{ x: number; y: number; fold: number; children?: React.ReactNode }> = ({ x, y, fold, children }) => (
  <div style={{ position: "absolute", left: x, top: y, width: 290, height: 580, zIndex: 20, transform: `rotateX(${(1 - fold) * 88}deg) rotate(-6deg)`, transformOrigin: "50% 100%", opacity: fold < 0.02 ? 0 : 1 }}>
    <div style={{ position: "absolute", inset: 0, background: C.cream, borderRadius: 52, boxShadow: lift(16) }} />
    <div style={{ position: "absolute", left: 18, top: 18, right: 18, bottom: 18, background: C.ink, borderRadius: 38, overflow: "hidden" }}>{children}</div>
    <div style={{ position: "absolute", left: 105, top: 30, width: 80, height: 22, background: C.ink, borderRadius: 99, zIndex: 2, boxShadow: `0 0 0 4px ${C.ink}` }} />
  </div>
);

export const S3Send: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const phone = pop(f, 3, 150, 12);
  const mon = pop(f, 8, 150, 12);
  // a paper cable between them gets snipped and falls away
  const snip = 26;
  const fall = ease(f, snip, snip + 18, 0, 1, Easing.in(Easing.quad));
  // the photo flies across
  const t = ease(f, 40, 82, 0, 1, Easing.inOut(Easing.cubic));
  const lifted = ease(f, 34, 42);
  const px = interpolate(t, [0, 1], [215, 735]);
  const py = interpolate(t, [0, 0.5, 1], [1060, 720, 1030]);
  const land = pop(f, 82, 260, 10);
  const tick = pop(f, 88, 200, 10);
  const cat = pop(f, 98, 140, 11);
  const arc = (k: number) => {
    const tt = k;
    return { x: interpolate(tt, [0, 1], [215, 735]) + 70, y: interpolate(tt, [0, 0.5, 1], [1060, 720, 1030]) + 70 };
  };
  return (
    <Camera len={len} bg={C.skyPale} from={1.03} to={1.0}>
      {/* paper sky: sun, drifting clouds, stacked bands */}
      <div style={{ position: "absolute", left: 760, top: 560, width: 170, height: 170, borderRadius: 99, background: C.yellow, boxShadow: lift(8), zIndex: 1 }} />
      <Cloud x={60 + f * 0.9} y={560} s={1.1} z={2} />
      <Cloud x={640 - f * 0.6} y={760} s={0.8} z={2} />
      <Bands colors={[C.sky, C.skyDeep, C.cream]} top={1270} gap={120} amp={24} drift={0.4} seed="s3" />
      {/* the cable: two halves that fall when snipped */}
      {[0, 1].map((side) => (
        <svg key={side} width={W} height={H} style={{ position: "absolute", inset: 0, zIndex: 15, transform: `translateY(${fall * 700}px) rotate(${(side ? 1 : -1) * fall * 24}deg)`, transformOrigin: side ? "540px 1290px" : "540px 1290px", opacity: fall > 0.96 ? 0 : 1 }}>
          <path d={side ? "M540 1290 C 640 1320, 700 1340, 790 1330" : "M300 1260 C 380 1330, 460 1300, 540 1290"} fill="none" stroke={C.ink} strokeWidth={16} strokeLinecap="round" />
        </svg>
      ))}
      {f >= snip - 2 && f <= snip + 8 && (
        <At x={500} y={1220} z={50}>
          <Tag color={C.yellow} size={40} style={{ transform: `rotate(-8deg) scale(${pop(f, snip - 2, 260, 10)})` }}>snip!</Tag>
        </At>
      )}
      <PhoneCard x={90} y={850} fold={Math.min(phone, 1.04)}>
        <div style={{ position: "absolute", inset: 14, top: 70, display: "grid", gridTemplateColumns: "1fr 1fr", gap: 8 }}>
          {[C.pinkSoft, C.sky, C.yellow, C.pinkPale, C.skyPale, C.cream].map((c, i) => <div key={i} style={{ height: 100, background: c, borderRadius: 8, opacity: i === 0 && lifted > 0.5 ? 0.25 : 1 }} />)}
        </div>
      </PhoneCard>
      <Monitor x={560} y={930} w={460} h={330} fold={Math.min(mon, 1.04)} screen={C.cream} z={18}>
        <div style={{ position: "absolute", inset: 0, transform: `scale(${land > 0.02 ? Math.min(land, 1.08) : 0})` }}>
          <Photo w={300} style={{ position: "absolute", left: 56, top: 6, boxShadow: "none", padding: 0, background: "none" }} />
        </div>
      </Monitor>
      {/* punched dotted trail and the flying photo */}
      {f > 40 && Array.from({ length: 16 }, (_, i) => {
        const k = i / 15;
        if (k > t) return null;
        const p = arc(k);
        return <div key={i} style={{ position: "absolute", left: p.x - 7, top: p.y - 7, width: 14, height: 14, borderRadius: 99, background: C.white, zIndex: 25, boxShadow: "0 3px 3px rgba(40,30,60,0.2)" }} />;
      })}
      {f >= 34 && f < 84 && (
        <div style={{ position: "absolute", left: px, top: py, zIndex: 30, transform: `scale(${0.5 + lifted * 0.5}) rotate(${(t - 0.5) * 24}deg)` }}>
          <Photo w={150} />
        </div>
      )}
      {/* tick and same-size label */}
      <div style={{ position: "absolute", left: 930, top: 880, zIndex: 40, transform: `scale(${Math.max(0, tick)})` }}>
        <div style={{ width: 110, height: 110, borderRadius: 99, background: C.pink, boxShadow: lift(10), display: "flex", alignItems: "center", justifyContent: "center" }}>
          <svg width={64} height={64} viewBox="0 0 24 24"><path d="M4 12.5l5 5L20 6.5" fill="none" stroke={C.cream} strokeWidth={3.6} strokeLinecap="round" strokeLinejoin="round" /></svg>
        </div>
      </div>
      <At x={590} y={1350} z={40} style={{ transform: `scale(${Math.max(0, pop(f, 92, 200, 11))}) rotate(-3deg)`, transformOrigin: "50% 50%" }}>
        <Tag color={C.cream} size={34}>3.24 MB → 3.24 MB</Tag>
      </At>
      <PaperCat src="shocked" x={360} y={1360 + (1 - Math.min(cat, 1.1)) * 600} w={330} z={45} />
      <CutWords text="full quality." y={230} size={124} color={C.ink} at={6} />
      <CutWords text="no cable." y={380} size={124} color={C.pink} at={snip} />
    </Camera>
  );
};

// ───────── 4 · every photo, every detail ─────────

const detailTags: { text: string; x: number; y: number; color: string; rot: number; size?: number }[] = [
  { text: "iPhone 15 Pro", x: 120, y: 560, color: C.cream, rot: -4, size: 44 },
  { text: "ISO 64", x: 60, y: 820, color: C.yellow, rot: 5 },
  { text: "ƒ1.78", x: 820, y: 760, color: C.pinkSoft, rot: -6 },
  { text: "1/120 s", x: 50, y: 1080, color: C.skyPale, rot: -5 },
  { text: "4K · 60 fps", x: 740, y: 1060, color: C.cream, rot: 4 },
  { text: "24 mm", x: 820, y: 560, color: C.skyPale, rot: 7 },
];

export const S4Detail: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const ph = pop(f, 2, 160, 12);
  const map = pop(f, 50, 150, 12);
  const pin = ease(f, 62, 72, 0, 1, Easing.in(Easing.quad));
  const pinBounce = pop(f, 72, 300, 9);
  return (
    <Camera len={len} bg={C.cream} from={1.04} to={1.0}>
      <Bands colors={[C.pinkPale, C.pinkSoft]} top={1580} gap={110} amp={20} drift={0.3} seed="s4" />
      <div style={{ position: "absolute", left: 270, top: 640, zIndex: 20, transform: `rotate(${-3 + Math.sin(f / 20) * 1.5}deg) scale(${Math.min(ph, 1.05)})` }}>
        <Photo w={540} />
      </div>
      {detailTags.map((d, i) => {
        const p = pop(f, 12 + i * 4, 190, 11);
        const x = interpolate(Math.min(p, 1.08), [0, 1], [450, d.x]);
        const y = interpolate(Math.min(p, 1.08), [0, 1], [900, d.y]);
        return (
          <At key={d.text} x={x} y={y} z={30} style={{ transform: `rotate(${d.rot}deg) scale(${Math.max(0, Math.min(p, 1.1))})`, transformOrigin: "50% 50%" }}>
            <Tag color={d.color} size={d.size ?? 50}>{d.text}</Tag>
          </At>
        );
      })}
      {/* paper map with a pin pushed in */}
      <div style={{ position: "absolute", left: 250, top: 1260, width: 580, height: 260, zIndex: 25, transform: `rotateX(${(1 - Math.min(map, 1.04)) * 88}deg) rotate(2deg)`, transformOrigin: "50% 0%", opacity: map > 0.02 ? 1 : 0 }}>
        <div style={{ position: "absolute", inset: 0, background: C.skyPale, borderRadius: 18, boxShadow: lift(14), overflow: "hidden" }}>
          <div style={{ position: "absolute", left: -20, right: -20, bottom: -40, height: 140, background: C.sky, borderRadius: "40% 60% 0 0" }} />
          <div style={{ position: "absolute", left: 0, right: 0, top: 70, height: 16, background: C.cream, transform: "rotate(-6deg)" }} />
          <div style={{ position: "absolute", left: 180, top: -10, width: 16, height: 300, background: C.cream, transform: "rotate(12deg)" }} />
          <div style={{ position: "absolute", left: 20, bottom: 18, fontFamily: fun, fontWeight: 800, fontSize: 34, color: C.ink }}>Marine Drive, Mumbai</div>
        </div>
      </div>
      {f >= 62 && (
        <div style={{ position: "absolute", left: 506, top: 1240 + (1 - pin) * -300, zIndex: 40, transform: `scaleY(${f >= 72 ? 0.9 + 0.1 * Math.min(pinBounce, 1) : 1})`, transformOrigin: "50% 100%" }}>
          <div style={{ width: 60, height: 60, borderRadius: 99, background: C.pink, boxShadow: lift(10) }} />
          <div style={{ width: 6, height: 50, background: C.ink, margin: "-4px auto 0", borderRadius: 3 }} />
        </div>
      )}
      <CutWords text="every photo," y={220} size={118} color={C.ink} at={4} />
      <CutWords text="every detail." y={360} size={118} color={C.pink} at={16} />
    </Camera>
  );
};

// ───────── 5 · screenshot pile: take five, paste them all ─────────

const Shot: React.FC<{ i: number }> = ({ i }) => {
  const tones = [C.sky, C.pinkSoft, C.yellow, C.skyDeep, C.pink];
  return (
    <div style={{ width: 400, height: 280, background: C.white, borderRadius: 12, padding: 14, boxShadow: lift(12) }}>
      <div style={{ height: 34, borderRadius: 6, background: tones[i % tones.length], marginBottom: 14 }} />
      <div style={{ display: "flex", gap: 12 }}>
        <div style={{ width: 120, height: 170, borderRadius: 8, background: C.creamDeep }} />
        <div style={{ flex: 1 }}>
          {[0, 1, 2, 3, 4].map((k) => <div key={k} style={{ height: 18, width: `${90 - ((k * 17 + i * 11) % 40)}%`, borderRadius: 6, background: k === 0 ? tones[(i + 2) % 5] : "#E8E1D6", marginBottom: 14 }} />)}
        </div>
      </div>
    </div>
  );
};

export const S5Pile: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const drops = [6, 13, 20, 27, 34];
  const doc = pop(f, 46, 150, 13);
  const gather = ease(f, 54, 74, 0, 1, Easing.inOut(Easing.cubic));
  const count = drops.filter((d) => f >= d + 4).length;
  return (
    <Camera len={len} bg={C.pinkSoft} from={1.0} to={1.05}>
      {/* desk seen from above: a cream mat */}
      <Card x={60} y={560} w={960} h={1240} color={C.pinkPale} r={30} d={10} />
      {/* the document they all go into */}
      <div style={{ position: "absolute", left: 300, top: 1150, width: 480, height: 600, zIndex: 20, transform: `translateY(${(1 - Math.min(doc, 1.05)) * 900}px) rotate(-2deg)` }}>
        <div style={{ position: "absolute", inset: 0, background: C.white, borderRadius: 18, boxShadow: lift(16), padding: 28 }}>
          <div style={{ fontFamily: fun, fontWeight: 900, fontSize: 40, color: C.ink }}>Report.docx</div>
          <div style={{ height: 14, width: "70%", background: "#E8E1D6", borderRadius: 6, marginTop: 14 }} />
        </div>
      </div>
      {drops.map((d, i) => {
        if (f < d) return null;
        const p = ease(f, d, d + 7, 0, 1, Easing.in(Easing.cubic));
        const rx = (random(`shot${i}`) - 0.5) * 220;
        const ry = (random(`shoty${i}`) - 0.5) * 220;
        const rr = (random(`shotr${i}`) - 0.5) * 26;
        const pileX = 340 + rx;
        const pileY = 760 + ry;
        const docX = 336 + (i % 2) * 210;
        const docY = 1250 + Math.floor(i / 2) * 150;
        const x = interpolate(gather, [0, 1], [pileX, docX]);
        const y = interpolate(gather, [0, 1], [pileY, docY]);
        const s = interpolate(gather, [0, 1], [1, 0.48]) * (1.6 - p * 0.6);
        const r = interpolate(gather, [0, 1], [rr, 0]);
        return (
          <div key={i} style={{ position: "absolute", left: x, top: y, zIndex: 30 + i, transform: `scale(${s}) rotate(${r}deg)`, transformOrigin: "0 0", filter: `drop-shadow(0 ${30 * (1 - p)}px ${20 * (1 - p)}px rgba(40,30,60,0.25))` }}>
            <Shot i={i} />
          </div>
        );
      })}
      {/* counter badge */}
      {count > 0 && (
        <div style={{ position: "absolute", left: 820, top: 610, zIndex: 50, transform: `scale(${pop(f, drops[count - 1] + 4, 280, 9)}) rotate(8deg)` }}>
          <div style={{ width: 130, height: 130, borderRadius: 99, background: C.yellow, boxShadow: lift(12), display: "flex", alignItems: "center", justifyContent: "center", fontFamily: fun, fontWeight: 900, fontSize: 76, color: C.ink }}>{count}</div>
        </div>
      )}
      <CutWords text="take five." y={230} size={124} color={C.ink} at={4} />
      <CutWords text="paste them all." y={380} size={110} color={C.pink} at={50} />
    </Camera>
  );
};

// ───────── 6 · lives on any edge of your screen ─────────

export const S6Edge: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const mon = pop(f, 2, 150, 13);
  const swingEnd = 50;
  const amp = interpolate(f, [0, swingEnd], [20, 10], { extrapolateRight: "clamp" });
  const swing = Math.sin(f / 7) * amp;
  const jump = ease(f, swingEnd, swingEnd + 10, 0, 1, Easing.out(Easing.quad));
  const slide = ease(f, swingEnd + 10, len, 0, 1, Easing.inOut(Easing.cubic));
  const onTrapeze = f < swingEnd;
  // monitor box
  const mx = 90, my = 640, mw = 860, mh = 640;
  return (
    <Camera len={len} bg={C.sky} from={1.02} to={1.0}>
      <Cloud x={40 + f} y={540} s={0.9} z={1} />
      <Bands colors={[C.skyDeep, C.cream]} top={1500} gap={130} amp={24} drift={0.3} seed="s6" />
      <Monitor x={mx} y={my} w={mw} h={mh} fold={Math.min(mon, 1.03)} screen={C.pinkPale} z={10}>
        <div style={{ position: "absolute", left: 40, top: 40, width: 300, height: 30, borderRadius: 8, background: C.pinkSoft }} />
        <div style={{ position: "absolute", left: 40, top: 96, width: 520, height: 22, borderRadius: 8, background: C.cream }} />
        <div style={{ position: "absolute", left: 40, top: 136, width: 440, height: 22, borderRadius: 8, background: C.cream }} />
      </Monitor>
      {/* trapeze hung from the top edge of the screen; the cat hangs by its paws */}
      {onTrapeze && (
        <div style={{ position: "absolute", left: 540, top: my + 4, width: 0, height: 0, zIndex: 30, transform: `rotate(${swing}deg)`, transformOrigin: "0 0" }}>
          <div style={{ position: "absolute", left: -120, top: 0, width: 5, height: 250, background: C.ink }} />
          <div style={{ position: "absolute", left: 115, top: 0, width: 5, height: 250, background: C.ink }} />
          <div style={{ position: "absolute", left: -150, top: 240, width: 300, height: 22, background: C.pink, borderRadius: 99, boxShadow: lift(8) }} />
          <PaperCat src="shocked" x={-150} y={232} w={300} origin="50% 0%" />
        </div>
      )}
      {!onTrapeze && (
        <div style={{ position: "absolute", zIndex: 30, left: interpolate(jump, [0, 1], [400, 790]), top: interpolate(jump, [0, 1], [my + 240, my - 40]) + slide * 520, transform: `rotate(${interpolate(jump, [0, 1], [0, -8]) + Math.sin(f / 3) * slide * 2}deg)` }}>
          <PaperCat src="shocked" x={0} y={0} w={260} />
        </div>
      )}
      {/* the trapeze left behind, still swinging */}
      {!onTrapeze && (
        <div style={{ position: "absolute", left: 540, top: my + 4, width: 0, height: 0, zIndex: 25, transform: `rotate(${Math.sin(f / 6) * 14 * (1 - slide)}deg)`, transformOrigin: "0 0" }}>
          <div style={{ position: "absolute", left: -120, top: 0, width: 5, height: 250, background: C.ink }} />
          <div style={{ position: "absolute", left: 115, top: 0, width: 5, height: 250, background: C.ink }} />
          <div style={{ position: "absolute", left: -150, top: 240, width: 300, height: 22, background: C.pink, borderRadius: 99, boxShadow: lift(8) }} />
        </div>
      )}
      <CutWords text="on any edge" y={230} size={124} color={C.ink} at={4} />
      <CutWords text="of your screen" y={380} size={110} color={C.pink} at={14} />
    </Camera>
  );
};

// ───────── 7 · name it, then just ask ─────────

export const S7Ask: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const cat = pop(f, 2, 140, 12);
  const bubble = pop(f, 14, 180, 11);
  const said = "hey, tidy my downloads";
  const typed = Math.floor(interpolate(f, [18, 40], [0, said.length], { extrapolateLeft: "clamp", extrapolateRight: "clamp" }));
  const screen = pop(f, 40, 170, 12);
  const badge = ease(f, 80, 92, 0, 1, Easing.bezier(0.5, 0, 0.3, 1.3));
  // cursor that clicks by itself
  const stops = [[700, 820], [700, 900], [700, 980]];
  const seg = Math.min(2, Math.max(0, Math.floor((f - 50) / 10)));
  const k = ease(f, 50 + seg * 10, 50 + seg * 10 + 6);
  const from = seg === 0 ? [980, 1200] : stops[seg - 1];
  const to = stops[seg];
  const cx = interpolate(k, [0, 1], [from[0], to[0]]);
  const cy = interpolate(k, [0, 1], [from[1], to[1]]);
  return (
    <Camera len={len} bg={C.cream} from={1.0} to={1.05}>
      <Bands colors={[C.skyPale, C.sky]} top={1520} gap={120} amp={22} drift={0.3} seed="s7" />
      {/* sound waves: cut-paper rings stacking out from the cat */}
      {[0, 1, 2, 3].map((i) => {
        const p = pop(f, 6 + i * 5, 150, 13);
        const col = [C.pinkPale, C.skyPale, C.pinkSoft, C.yellow][i];
        const r = 260 + i * 110;
        return <div key={i} style={{ position: "absolute", left: 540 - r, top: 1250 - r, width: r * 2, height: r * 2, borderRadius: 999, border: `26px solid ${col}`, zIndex: 5 - i, transform: `scale(${Math.max(0, Math.min(p, 1.06))})`, boxShadow: "0 8px 12px rgba(40,30,60,0.15)" }} />;
      })}
      <div style={{ position: "absolute", left: 0, top: 0, width: W, height: H, zIndex: 10, transform: `translateY(${(1 - Math.min(cat, 1.05)) * 700}px)` }}>
        <PaperCat src="earphones" x={330} y={1010} w={420} />
        {/* hello, my name is: you pick */}
        <div style={{ position: "absolute", left: 470, top: 1390, width: 220, zIndex: 12, transform: `rotate(-8deg) rotateY(${(1 - badge) * 90}deg)`, opacity: badge > 0.02 ? 1 : 0 }}>
          <div style={{ background: C.white, borderRadius: 14, overflow: "hidden", boxShadow: lift(12), border: `4px solid ${C.pink}`, textAlign: "center" }}>
            <div style={{ background: C.pink, color: C.white, fontFamily: ui, fontWeight: 800, padding: "6px 0 8px" }}>
              <div style={{ fontSize: 28, letterSpacing: 2, lineHeight: 1 }}>HELLO</div>
              <div style={{ fontSize: 16, letterSpacing: 1 }}>my name is</div>
            </div>
            <div style={{ fontFamily: fun, fontWeight: 800, fontSize: 32, color: C.ink, padding: "12px 6px 14px", lineHeight: 1 }}>
              <span style={{ borderBottom: "3px dashed #9A93A6", padding: "0 10px" }}>you pick</span>
            </div>
          </div>
        </div>
      </div>
      {/* what you said */}
      <div style={{ position: "absolute", left: 70, top: 600, zIndex: 30, transform: `scale(${Math.max(0, Math.min(bubble, 1.08))}) rotate(-3deg)`, transformOrigin: "10% 100%" }}>
        <div style={{ background: C.white, border: `5px solid ${C.ink}`, borderRadius: 40, padding: "22px 30px", fontFamily: fun, fontWeight: 800, fontSize: 44, color: C.ink, boxShadow: "0 10px 0 rgba(40,30,60,0.15)", minWidth: 200 }}>
          {said.slice(0, typed)}
          <span style={{ opacity: f % 16 < 8 ? 1 : 0 }}>|</span>
        </div>
      </div>
      {/* a small window it works in by itself */}
      <div style={{ position: "absolute", left: 600, top: 760, width: 400, zIndex: 25, transform: `rotateX(${(1 - Math.min(screen, 1.04)) * 88}deg) rotate(2deg)`, transformOrigin: "50% 0%", opacity: screen > 0.02 ? 1 : 0 }}>
        <div style={{ background: C.white, borderRadius: 18, boxShadow: lift(14), padding: "16px 18px" }}>
          <div style={{ fontFamily: fun, fontWeight: 800, fontSize: 30, color: C.ink, marginBottom: 10 }}>Downloads</div>
          {["Photos", "Bills", "Music"].map((n, i) => {
            const done = f >= 56 + i * 10;
            return (
              <div key={n} style={{ display: "flex", alignItems: "center", gap: 12, height: 66, borderRadius: 12, padding: "0 12px", marginBottom: 8, background: done ? C.pinkPale : "#F3EEE6", fontFamily: ui, fontWeight: 700, fontSize: 28, color: C.ink }}>
                <div style={{ width: 38, height: 30, borderRadius: 6, background: done ? C.pink : C.sky }} /> {n}
                <div style={{ flex: 1 }} />
                {done && <span style={{ color: C.pink, fontSize: 32 }}>✓</span>}
              </div>
            );
          })}
        </div>
      </div>
      {f >= 50 && f < 86 && <Cursor x={cx} y={cy} press={f % 10 >= 6 && f % 10 <= 8 ? 1 : 0} />}
      {[0, 1, 2].map((i) => <Click key={i} x={710} y={830 + i * 80} at={56 + i * 10} />)}
      <CutWords text="name it." y={230} size={124} color={C.ink} at={4} />
      <CutWords text="then just ask." y={380} size={110} color={C.pink} at={16} />
    </Camera>
  );
};

// ───────── 8 · the book closes: Shiki, coming soon ─────────

export const S8End: React.FC<{ len: number }> = ({ len }) => {
  const f = useCurrentFrame();
  const close = ease(f, 0, 22, 0, 1, Easing.bezier(0.6, 0, 0.3, 1.15));
  const cat = pop(f, 46, 150, 11);
  return (
    <Camera len={len} bg={C.pinkSoft} from={1.0} to={1.04}>
      {/* the back cover lying flat, then the front cover swings shut over it */}
      <Card x={100} y={330} w={880} h={1260} color={C.creamDeep} r={22} d={16} />
      <div style={{ position: "absolute", left: 100, top: 330, width: 880, height: 1260, zIndex: 10, perspective: 2400 }}>
        <div style={{ position: "absolute", inset: 0, transformOrigin: "0% 50%", transform: `rotateY(${(1 - close) * -160}deg)`, transformStyle: "preserve-3d" }}>
          <div style={{ position: "absolute", inset: 0, background: C.sky, borderRadius: 22, boxShadow: lift(22), backfaceVisibility: "hidden", overflow: "hidden" }}>
            {/* cover art: stacked paper hills and a moon */}
            <div style={{ position: "absolute", left: 600, top: 90, width: 150, height: 150, borderRadius: 99, background: C.yellow, boxShadow: lift(8) }} />
            <div style={{ position: "absolute", left: -60, right: -60, bottom: -80, height: 420, background: C.skyDeep, borderRadius: "50% 50% 0 0", boxShadow: lift(10) }} />
            <div style={{ position: "absolute", left: -120, right: 200, bottom: -120, height: 300, background: C.cream, borderRadius: "50% 50% 0 0", boxShadow: lift(10) }} />
          </div>
          <div style={{ position: "absolute", inset: 0, background: C.cream, borderRadius: 22, transform: "rotateY(180deg)", backfaceVisibility: "hidden" }} />
        </div>
      </div>
      {f > 20 && (
        <>
          <CutWords text="Shiki" y={520} size={230} color={C.cream} edge={C.ink} font={pixel} weight={700} at={22} stagger={3} />
          <CutWords text="coming soon" y={800} size={128} color={C.pink} edge={C.cream} at={34} />
          <CutWords text="for Windows" y={960} size={72} color={C.ink} edge={C.cream} at={42} />
        </>
      )}
      <PaperCat src="megaphone" x={360} y={1180 + (1 - Math.min(cat, 1.08)) * 800} w={700} z={40} />
      <Confetti at={30} n={46} seed="end" />
    </Camera>
  );
};

export const scenes = { S1Open, S2Write, S3Send, S4Detail, S5Pile, S6Edge, S7Ask, S8End, H };
