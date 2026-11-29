import React from "react";
import { AbsoluteFill } from "remotion";
import { ChalkClouds, FeltStars, GridStars, Sardines } from "./Backgrounds";
import { GalleryCard, TransferCard, WritingCard } from "./Mockups";
import { At, Cat, MicIcon, Question, SLIDE_H, SLIDE_W, Tape, Wordmark, fun, night, pink, tornLeft, ui } from "./parts";

// "Shiki takes questions": a 6-slide Instagram carousel (1080×1350 each) drawn as one
// 6480×1350 panorama, so things cross every slide edge: the torn paper, tape, the mic
// cable that runs from the press mics on slide 1 to the megaphone on slide 6, the photo
// that arrived flying into the gallery, sardines and a cloud drifting over, and paw
// prints walking to the end.
// Render the panorama with `npx remotion still ShikiCarousel`, then slice it
// (see ad/tools/slice_carousel.py).

export const SLIDES = 6;
export const PANO_W = SLIDE_W * SLIDES;

const S = (k: number, x: number) => k * SLIDE_W + x; // slide-local x to panorama x

// where each paper starts (slide k's paper begins a little before its left edge, so
// the torn edge peeks onto the slide before)
const seams = [0, -34, -26, -38, -30, -36];
const papers: { Bg: React.FC<{ w: number; h: number; seed?: string }>; seed: string }[] = [
  { Bg: FeltStars, seed: "felt1" },
  { Bg: GridStars, seed: "grid1" },
  { Bg: Sardines, seed: "fish1" },
  { Bg: ChalkClouds, seed: "cloud1" },
  { Bg: GridStars, seed: "grid2" },
  { Bg: FeltStars, seed: "felt2" },
];

const Papers: React.FC = () => (
  <>
    {papers.map(({ Bg, seed }, k) => {
      const start = k === 0 ? 0 : k * SLIDE_W + seams[k] - 44;
      const end = k === SLIDES - 1 ? PANO_W : (k + 1) * SLIDE_W + seams[k + 1] + 60;
      const w = end - start;
      const torn = k > 0;
      return (
        <div key={k} style={{ position: "absolute", left: start, top: 0, width: w, height: SLIDE_H, filter: torn ? "drop-shadow(-10px 0 14px rgba(30,20,40,0.28))" : undefined }}>
          {torn && <div style={{ position: "absolute", inset: 0, background: "#FCFBF7", clipPath: tornLeft(`${seed}-w`, SLIDE_H, 34, 9, w) }} />}
          <div style={{ position: "absolute", inset: 0, overflow: "hidden", clipPath: torn ? tornLeft(`${seed}-p`, SLIDE_H, 46, 7, w) : undefined }}>
            <Bg w={w} h={SLIDE_H} seed={seed} />
          </div>
        </div>
      );
    })}
  </>
);

// the press-mic cable, one path across all six slides (panorama coords)
const cable = [
  "M 700 1400",
  "C 820 1330, 960 1290, 1080 1300",
  "S 1350 1340, 1560 1300",
  "S 1900 1240, 2160 1290",
  // slide 3 says "no cable", so the cable ducks out of the frame there
  "C 2300 1330, 2380 1440, 2500 1460",
  "L 3000 1460",
  "C 3150 1460, 3160 1320, 3240 1300",
  "S 3700 1250, 3900 1300",
  "S 4180 1340, 4320 1310",
  "S 4900 1260, 5150 1310",
  "S 5500 1330, 5700 1380",
  "C 5820 1410, 5915 1360, 5918 1215",
].join(" ");

const Cable: React.FC = () => (
  <svg width={PANO_W} height={SLIDE_H} style={{ position: "absolute", inset: 0, zIndex: 5 }}>
    <path d={cable} fill="none" stroke="rgba(20,16,30,0.25)" strokeWidth={20} strokeLinecap="round" transform="translate(4 8)" />
    <path d={cable} fill="none" stroke="#1B1B22" strokeWidth={16} strokeLinecap="round" />
    <path d={cable} fill="none" stroke="#4A4A58" strokeWidth={4} strokeLinecap="round" transform="translate(-2 -4)" />
  </svg>
);

/** Big headline in the playful face. */
const Headline: React.FC<{ x: number; y: number; w?: number; color: string; size?: number; shadow?: string; children: React.ReactNode; align?: "left" | "center" }> = ({
  x, y, w = 940, color, size = 112, shadow, children, align = "left",
}) => (
  <At x={x} y={y} w={w} z={20}>
    <div style={{ fontFamily: fun, fontWeight: 900, fontSize: size, lineHeight: 0.98, color, textAlign: align, letterSpacing: -1, textShadow: shadow }}>
      {children}
    </div>
  </At>
);

const Sub: React.FC<{ x: number; y: number; w?: number; color: string; children: React.ReactNode; align?: "left" | "center" }> = ({ x, y, w = 900, color, children, align = "left" }) => (
  <At x={x} y={y} w={w} z={20}>
    <div style={{ fontFamily: ui, fontWeight: 700, fontSize: 34, lineHeight: 1.3, color, textAlign: align }}>{children}</div>
  </At>
);

/** Little amber paw prints, walking. */
const Paws: React.FC<{ from: [number, number]; to: [number, number]; n: number; z?: number }> = ({ from, to, n, z = 25 }) => {
  const ang = (Math.atan2(to[1] - from[1], to[0] - from[0]) * 180) / Math.PI + 90;
  return (
    <>
      {Array.from({ length: n }, (_, i) => {
        const t = i / (n - 1);
        const side = i % 2 === 0 ? -1 : 1;
        const x = from[0] + (to[0] - from[0]) * t + side * 14;
        const y = from[1] + (to[1] - from[1]) * t + side * 14;
        return (
          <At key={i} x={x - 26} y={y - 26} w={52} h={52} rot={ang} z={z}>
            <svg width={52} height={52} viewBox="0 0 24 24">
              <ellipse cx="12" cy="16" rx="5.5" ry="4.6" fill={night.amber} stroke="#7A4A10" strokeWidth={0.8} />
              <circle cx="5" cy="10" r="2.4" fill={night.amber} stroke="#7A4A10" strokeWidth={0.8} />
              <circle cx="9.3" cy="5.8" r="2.4" fill={night.amber} stroke="#7A4A10" strokeWidth={0.8} />
              <circle cx="14.7" cy="5.8" r="2.4" fill={night.amber} stroke="#7A4A10" strokeWidth={0.8} />
              <circle cx="19" cy="10" r="2.4" fill={night.amber} stroke="#7A4A10" strokeWidth={0.8} />
            </svg>
          </At>
        );
      })}
    </>
  );
};

/** A loose sardine that swims across a slide edge. */
const LooseFish: React.FC<{ x: number; y: number; rot?: number; s?: number }> = ({ x, y, rot = 0, s = 1.5 }) => (
  <At x={x} y={y} w={240 * s} h={60 * s} rot={rot} z={26}>
    <svg width={240 * s} height={60 * s} viewBox="-100 -30 240 60" style={{ filter: "drop-shadow(0 6px 6px rgba(20,30,60,0.25))" }}>
      <defs>
        <linearGradient id={`lf-${x}`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#3D6696" />
          <stop offset="0.45" stopColor="#9DB7D6" />
          <stop offset="0.7" stopColor="#E4ECF5" />
          <stop offset="1" stopColor="#B9CBE0" />
        </linearGradient>
      </defs>
      <path d="M96 0 L128 -18 Q122 0 128 18 Z" fill="#5B7FA8" />
      <path d="M-92 2 Q-80 -22 -30 -24 Q40 -24 98 -2 Q40 20 -30 20 Q-80 20 -92 2 Z" fill={`url(#lf-${x})`} />
      <path d="M-70 -14 Q0 -26 92 -4" fill="none" stroke="#2F4F7A" strokeWidth={5} strokeLinecap="round" opacity={0.75} />
      <path d="M-60 9 Q0 16 80 3" fill="none" stroke="#FFFFFF" strokeWidth={4} strokeLinecap="round" opacity={0.8} />
      <path d="M10 -22 L28 -32 L40 -22 Z" fill="#7C9CC2" />
      <circle cx={-76} cy={-2} r={5.5} fill="#F6F3EA" />
      <circle cx={-76} cy={-2} r={3} fill="#1F2D44" />
    </svg>
  </At>
);

/** A sticky note. */
const Note: React.FC<{ x: number; y: number; w?: number; rot?: number; color?: string; title: string; body: string }> = ({ x, y, w = 300, rot = 0, color = "#FFE58A", title, body }) => (
  <At x={x} y={y} w={w} rot={rot} z={22}>
    <div style={{ background: color, padding: "22px 22px 24px", boxShadow: "0 14px 20px rgba(40,30,20,0.22), 0 2px 3px rgba(40,30,20,0.2)", borderRadius: 4 }}>
      <div style={{ fontFamily: fun, fontWeight: 900, fontSize: 36, lineHeight: 1.02, color: "#16161C" }}>{title}</div>
      <div style={{ fontFamily: ui, fontWeight: 700, fontSize: 22, lineHeight: 1.3, color: "#3A3540", marginTop: 8 }}>{body}</div>
    </div>
  </At>
);

/** The photo that flies from the phone (slide 3) to the PC (slide 4). */
const FlyingPhoto: React.FC = () => (
  <>
    <At x={S(3, -90)} y={990} w={190} h={190} rot={10} z={28}>
      <div style={{ width: "100%", height: "100%", background: "#fff", padding: 12, boxShadow: "0 16px 26px rgba(20,30,60,0.35)", borderRadius: 6 }}>
        <div style={{ width: "100%", height: "100%", background: "linear-gradient(180deg, #FF9A6B 0%, #FFC07A 45%, #4A78B8 46%, #2B4F86 100%)", position: "relative", overflow: "hidden" }}>
          <div style={{ position: "absolute", left: "50%", top: "44%", width: 54, height: 54, marginLeft: -27, marginTop: -27, borderRadius: 99, background: "#FFF1C2" }} />
        </div>
      </div>
    </At>
  </>
);

export const Carousel: React.FC = () => {
  return (
    <AbsoluteFill style={{ width: PANO_W, height: SLIDE_H, background: "#2F7FCB", overflow: "hidden" }}>
      <Papers />
      <Cable />

      {/* ───────── 1 · cover: felt stars ───────── */}
      <At x={S(0, 70)} y={84} z={30}>
        <div style={{ display: "flex", alignItems: "center", gap: 14, background: "#fff", borderRadius: 99, padding: "12px 26px 12px 20px", fontFamily: ui, fontWeight: 800, fontSize: 26, letterSpacing: 2, color: "#16161C", boxShadow: "0 8px 0 rgba(10,30,70,0.25)" }}>
          <span style={{ width: 18, height: 18, borderRadius: 99, background: "#FF3B4E", boxShadow: "0 0 0 6px rgba(255,59,78,0.25)" }} />
          LIVE · PRESS CONFERENCE
        </div>
      </At>
      <Headline x={S(0, 64)} y={196} color="#fff" size={132} shadow="0 8px 0 #1C4F8A">
        The cat<br />is taking<br /><span style={{ color: "#FFD23F" }}>questions.</span>
      </Headline>
      <Sub x={S(0, 70)} y={622} w={520} color="#E6F1FF">
        Shiki, the cat on your Windows desktop, answers the press. Swipe →
      </Sub>
      <Cat src="mics" x={S(0, -62)} y={706} w={1142} z={15} />
      <At x={S(0, 650)} y={300} z={24} rot={8}>
        <div style={{ fontFamily: fun, fontWeight: 900, fontSize: 40, color: "#16161C", background: "#FFD23F", padding: "10px 22px", borderRadius: 14, boxShadow: "0 8px 0 rgba(10,30,70,0.3)" }}>
          new updates!
        </div>
      </At>

      {/* seam 1 → 2 */}
      <Tape x={S(1, -110)} y={120} w={230} rot={-14} color="#FFD23F" stripes />

      {/* ───────── 2 · writing help: grid paper ───────── */}
      <Question x={S(1, 70)} y={70} w={640} text={<>Can it fix what I type? In <i>any</i> app?</>} />
      <Headline x={S(1, 70)} y={330} w={960} color={pink} size={100}>
        Select any text.<br />Fixed in place.
      </Headline>
      <At x={S(1, 72)} y={556} z={21}>
        <div style={{ display: "flex", alignItems: "center", gap: 12 }}>
          {["Mail", "Chats", "Docs", "Notes", "anywhere"].map((t, i) => (
            <div key={t} style={{ fontFamily: fun, fontWeight: 800, fontSize: 30, color: i === 4 ? "#fff" : "#16161C", background: i === 4 ? pink : "#fff", border: "4px solid #16161C", borderRadius: 99, padding: "6px 20px 9px", boxShadow: "0 5px 0 #16161C" }}>
              {t}
            </div>
          ))}
        </div>
      </At>
      <At x={S(1, 470)} y={650} rot={2} z={23}>
        <WritingCard w={570} />
      </At>
      <Tape x={S(1, 760)} y={622} w={170} h={46} rot={8} color="#9FE3F0" />
      <Note x={S(1, 64)} y={680} w={370} rot={-4} color="#FFB3D1" title="Hinglish stays Hinglish." body="“kal pakka bhejta hu” gets fixed, not translated." />
      <Cat src="laptop" x={S(1, 0)} y={905} w={420} z={24} />

      {/* seam 2 → 3: sardines swim over */}
      <LooseFish x={S(2, -250)} y={505} rot={-6} s={1.1} />
      <LooseFish x={S(2, -150)} y={588} rot={-2} s={0.8} />

      {/* ───────── 3 · full quality, no cable: sardines ───────── */}
      <Question x={S(2, 340)} y={70} w={640} tail="down-right" rot={2} text={<>And my iPhone photos? Full quality? No cable??</>} />
      <At x={S(2, 60)} y={380} w={960} rot={-2} z={20}>
        <div style={{ background: "#FFFCEF", border: "5px solid #16161C", borderRadius: 26, padding: "26px 34px 30px", boxShadow: "0 12px 0 rgba(30,50,90,0.25)" }}>
          <div style={{ fontFamily: fun, fontWeight: 900, fontSize: 118, lineHeight: 0.95, color: "#1F3A68", letterSpacing: -1 }}>Byte for byte.</div>
          <div style={{ fontFamily: fun, fontWeight: 800, fontSize: 46, color: pink, marginTop: 10 }}>(and bite for bite.)</div>
        </div>
      </At>
      <Tape x={S(2, 80)} y={350} w={180} h={48} rot={-12} color="#FFB3D1" />
      <At x={S(2, 560)} y={700} rot={3} z={23}>
        <TransferCard w={480} />
      </At>
      <Cat src="shocked" x={S(2, 90)} y={690} w={360} z={22} />

      {/* seam 3 → 4: the photo that arrived flies into the gallery */}
      <FlyingPhoto />

      {/* ───────── 4 · photo details: clouds ───────── */}
      <Question x={S(3, 70)} y={70} w={600} tail="down-left" text={<>Okay… and what's <i>in</i> the photos?</>} />
      <Headline x={S(3, 70)} y={330} w={940} color="#14335A" size={110} shadow="0 5px 0 #fff">
        Every photo,<br />every detail.
      </Headline>
      <Sub x={S(3, 72)} y={562} w={940} color="#14335A">
        Camera, ISO, ƒ, shutter, 4K and where it was taken. Pick a few, then Share.
      </Sub>
      <At x={S(3, 50)} y={690} rot={-1.5} z={23}>
        <GalleryCard w={980} />
      </At>
      <Tape x={S(3, 420)} y={668} w={200} h={48} rot={-5} color="#FFD23F" />

      {/* seam 4 → 5: a paper cloud drifts over */}
      <At x={S(4, -200)} y={250} w={250} h={150} rot={-6} z={26}>
        <svg width={250} height={150} viewBox="0 0 250 150" style={{ filter: "drop-shadow(0 8px 8px rgba(30,50,90,0.25))" }}>
          <path d="M40 130 Q8 130 10 100 Q12 72 44 74 Q46 34 88 34 Q112 6 148 24 Q186 18 196 56 Q236 58 238 96 Q240 130 204 130 Z" fill="#FBFDFF" stroke="#D9E6F2" strokeWidth={3} />
        </svg>
      </At>

      {/* ───────── 5 · and the rest: grid paper ───────── */}
      <Question x={S(4, 70)} y={70} w={560} text={<>What else can it do?</>} />
      <Headline x={S(4, 70)} y={300} w={940} color={pink} size={104}>
        Name it.<br />Then just ask.
      </Headline>
      <Note x={S(4, 70)} y={560} w={300} rot={-3} color="#FFE58A" title="Do it for me" body="It clicks through the screen for you." />
      <Note x={S(4, 400)} y={590} w={300} rot={2.5} color="#BFF0D4" title="Screenshot pile" body="Take five, paste them all at once." />
      <Note x={S(4, 90)} y={830} w={300} rot={2} color="#C9D9FF" title="Whole web page" body="One screenshot, top to bottom." />
      <Note x={S(4, 420)} y={870} w={290} rot={-2.5} color="#FFD0B0" title="Any screen edge" body="Hangs from the top, slides down the sides." />
      <Note x={S(4, 400)} y={1090} w={290} rot={-1.5} color="#F7C4E0" title="Files & meetings" body="Converts files. Writes the meeting notes." />
      <Cat src="earphones" x={S(4, 700)} y={690} w={370} z={21} />
      <At x={S(4, 740)} y={590} rot={-6} z={24}>
        <div style={{ display: "flex", alignItems: "center", gap: 10, fontFamily: fun, fontWeight: 800, fontSize: 34, color: "#fff", background: night.ink, padding: "10px 20px", borderRadius: 99 }}>
          <MicIcon size={28} color={night.moon} /> listening…
        </div>
      </At>
      {/* a "hello, my name is" badge on the cat: you pick the name */}
      <At x={S(4, 770)} y={985} w={220} rot={-7} z={25}>
        <div style={{ background: "#fff", borderRadius: 14, overflow: "hidden", boxShadow: "0 8px 14px rgba(40,30,20,0.3)", border: "3px solid #E23B3B", textAlign: "center" }}>
          <div style={{ background: "#E23B3B", color: "#fff", fontFamily: ui, fontWeight: 800, padding: "6px 0 8px" }}>
            <div style={{ fontSize: 26, letterSpacing: 2, lineHeight: 1 }}>HELLO</div>
            <div style={{ fontSize: 15, letterSpacing: 1 }}>my name is</div>
          </div>
          <div style={{ fontFamily: fun, fontWeight: 800, fontSize: 30, color: "#16161C", padding: "12px 6px 14px", lineHeight: 1 }}>
            <span style={{ borderBottom: "3px dashed #9A93A6", padding: "0 10px" }}>you pick</span>
          </div>
        </div>
      </At>

      {/* seam 5 → 6: paws walk to the end */}
      <Paws from={[S(4, 800), 400]} to={[S(5, 210), 200]} n={8} />
      <Tape x={S(5, -100)} y={500} w={210} rot={78} color="#FFB3D1" stripes />

      {/* ───────── 6 · coming soon: felt stars ───────── */}
      <Question x={S(5, 340)} y={70} w={660} tail="down-right" rot={2} text={<>Okay okay. When can we get it?</>} />
      <Headline x={S(5, 0)} y={340} w={1080} color="#FFD23F" size={180} align="center" shadow="0 10px 0 #1C4F8A">
        COMING<br />SOON
      </Headline>
      <At x={S(5, 0)} y={735} w={1080} z={20}>
        <div style={{ display: "flex", justifyContent: "center", alignItems: "baseline", gap: 18 }}>
          <Wordmark size={76} />
          <span style={{ fontFamily: ui, fontWeight: 800, fontSize: 32, color: "#E6F1FF" }}>for Windows</span>
        </div>
      </At>
      <Cat src="megaphone" x={S(5, 10)} y={790} w={700} z={21} />
      <At x={S(5, 690)} y={1080} w={330} rot={-4} z={24}>
        <div style={{ fontFamily: fun, fontWeight: 900, fontSize: 36, lineHeight: 1.05, color: "#16161C", background: "#fff", padding: "18px 22px", borderRadius: 22, boxShadow: "0 8px 0 rgba(10,30,70,0.3)", textAlign: "center" }}>
          Follow so you don't miss launch day
        </div>
      </At>
    </AbsoluteFill>
  );
};
