import React from "react";
import { Img, staticFile } from "remotion";
import { night, ui } from "./parts";

// Generic mock-ups of Shiki's windows in its night-shift style. All names, files
// and places are made up.

const card: React.CSSProperties = {
  background: night.card,
  border: `2px solid ${night.line}`,
  borderRadius: 28,
  boxShadow: "0 30px 60px rgba(10,13,20,0.45), 0 6px 14px rgba(10,13,20,0.3)",
  fontFamily: ui,
  color: night.text,
  overflow: "hidden",
};

const Paw: React.FC<{ size?: number; color?: string }> = ({ size = 22, color = night.amber }) => (
  <svg width={size} height={size} viewBox="0 0 24 24">
    <ellipse cx="12" cy="16" rx="5.5" ry="4.6" fill={color} />
    <circle cx="5" cy="10" r="2.4" fill={color} />
    <circle cx="9.3" cy="5.8" r="2.4" fill={color} />
    <circle cx="14.7" cy="5.8" r="2.4" fill={color} />
    <circle cx="19" cy="10" r="2.4" fill={color} />
  </svg>
);

const Head: React.FC<{ title: string; right?: React.ReactNode }> = ({ title, right }) => (
  <div style={{ display: "flex", alignItems: "center", gap: 12, padding: "20px 26px", borderBottom: `2px solid ${night.line}`, background: night.panel }}>
    <Paw />
    <div style={{ fontWeight: 700, fontSize: 25 }}>{title}</div>
    <div style={{ flex: 1 }} />
    {right}
  </div>
);

const Pill: React.FC<{ children: React.ReactNode; accent?: boolean; size?: number }> = ({ children, accent, size = 21 }) => (
  <div
    style={{
      display: "inline-flex", alignItems: "center", gap: 8, padding: "10px 18px", borderRadius: 999,
      fontWeight: 700, fontSize: size, whiteSpace: "nowrap",
      background: accent ? night.moon : "#1C2435", color: accent ? "#06121F" : night.text,
      border: accent ? "none" : `2px solid ${night.line}`,
    }}
  >
    {children}
  </div>
);

const Check: React.FC<{ size?: number; color?: string }> = ({ size = 22, color = "#06121F" }) => (
  <svg width={size} height={size} viewBox="0 0 24 24">
    <path d="M4 12.5l5 5L20 6.5" fill="none" stroke={color} strokeWidth={3.2} strokeLinecap="round" strokeLinejoin="round" />
  </svg>
);

// ───────────── writing help ─────────────

export const WritingCard: React.FC<{ w: number }> = ({ w }) => (
  <div style={{ ...card, width: w }}>
    <Head title="Writing help" right={<span style={{ color: night.muted, fontSize: 19, fontWeight: 600 }}>in any app</span>} />
    <div style={{ padding: "22px 26px 26px" }}>
      <div style={{ fontSize: 17, fontWeight: 700, color: night.muted, letterSpacing: 2, marginBottom: 8 }}>YOU WROTE</div>
      <div style={{ fontSize: 26, lineHeight: 1.35, color: "#C9D1DE", background: "rgba(90,185,252,0.16)", borderRadius: 10, padding: "8px 12px" }}>
        i will send u the file tomorow, sorry for late
      </div>
      <div style={{ display: "flex", flexWrap: "wrap", gap: 10, margin: "20px 0" }}>
        <Pill accent><Check size={20} /> Fix spelling and grammar</Pill>
        <Pill>Make it shorter</Pill>
        <Pill>More polite</Pill>
        <Pill>Write a reply</Pill>
        <Pill>To Hindi</Pill>
      </div>
      <div style={{ fontSize: 17, fontWeight: 700, color: night.moon, letterSpacing: 2, marginBottom: 8 }}>FIXED</div>
      <div style={{ fontSize: 29, lineHeight: 1.35, fontWeight: 600, color: "#fff" }}>
        I'll send you the file tomorrow. Sorry for the delay.
      </div>
      <div style={{ display: "flex", gap: 10, marginTop: 20 }}>
        <Pill accent>Replace</Pill>
        <Pill>Copy</Pill>
        <Pill>Try again</Pill>
      </div>
    </div>
  </div>
);

// ───────────── phone gallery + details ─────────────

const thumbBgs = ["#F4B7C8", "#BFE3C9", "#FFE08A", "#B9D3F5", "#F7C59F", "#D7C6F2"];
const thumbCats = ["earphones", "shocked", "megaphone", "laptop", "mics", "shocked"];

/** A thumbnail tile with a cat photo on a pastel ground. */
const Thumb: React.FC<{ i: number; size: number; picked?: boolean; video?: string }> = ({ i, size, picked, video }) => (
  <div style={{ position: "relative", width: size, height: size, borderRadius: 14, overflow: "hidden", background: thumbBgs[i % thumbBgs.length] }}>
    <Img
      src={staticFile(`carousel/cats/${thumbCats[i % thumbCats.length]}.png`)}
      style={{ position: "absolute", left: "50%", bottom: -size * 0.08, height: size * 1.0, transform: "translateX(-50%)" }}
    />
    {picked && (
      <div style={{ position: "absolute", right: 8, bottom: 8, width: 32, height: 32, borderRadius: 99, background: night.moon, border: "3px solid #fff", display: "flex", alignItems: "center", justifyContent: "center" }}>
        <Check size={18} />
      </div>
    )}
    {video && (
      <div style={{ position: "absolute", left: 8, bottom: 8, fontSize: 15, fontWeight: 800, color: "#fff", background: "rgba(0,0,0,0.55)", borderRadius: 8, padding: "3px 7px" }}>{video}</div>
    )}
  </div>
);

const Stat: React.FC<{ k: string; v: string }> = ({ k, v }) => (
  <div style={{ flex: 1, textAlign: "center", padding: "12px 0" }}>
    <div style={{ fontSize: 27, fontWeight: 800, color: "#fff" }}>{v}</div>
    <div style={{ fontSize: 15, fontWeight: 700, color: night.muted, letterSpacing: 1.5, marginTop: 2 }}>{k}</div>
  </div>
);

export const GalleryCard: React.FC<{ w: number }> = ({ w }) => (
  <div style={{ ...card, width: w }}>
    <Head
      title="Phone"
      right={
        <div style={{ display: "flex", gap: 10 }}>
          <Pill size={19}>3 selected</Pill>
          <Pill size={19} accent>Share</Pill>
        </div>
      }
    />
    <div style={{ display: "flex", gap: 22, padding: 24 }}>
      {/* left: grid of thumbs, three picked */}
      <div style={{ display: "grid", gridTemplateColumns: "repeat(2, 1fr)", gap: 10, width: 300, flexShrink: 0 }}>
        {[0, 1, 2, 3, 4, 5].map((i) => (
          <Thumb key={i} i={i} size={145} picked={i === 0 || i === 2 || i === 3} video={i === 4 ? "0:12" : undefined} />
        ))}
      </div>
      {/* right: the details panel */}
      <div style={{ flex: 1, background: night.panel, border: `2px solid ${night.line}`, borderRadius: 20, overflow: "hidden" }}>
        <div style={{ padding: "18px 20px 10px" }}>
          <div style={{ fontSize: 15, fontWeight: 700, color: night.muted, letterSpacing: 2 }}>SAT · 14 NOV · 6:42 PM</div>
          <div style={{ fontSize: 26, fontWeight: 800, marginTop: 8 }}>iPhone 15 Pro</div>
          <div style={{ fontSize: 20, fontWeight: 600, color: "#C9D1DE", marginTop: 4 }}>Main Camera — 24 mm ƒ1.78</div>
          <div style={{ display: "flex", gap: 8, marginTop: 12, flexWrap: "wrap" }}>
            {["HEIF", "48 MP", "8064 × 6048", "6.1 MB"].map((t) => (
              <span key={t} style={{ fontSize: 16, fontWeight: 700, background: "#1C2435", borderRadius: 8, padding: "5px 9px", color: "#C9D1DE" }}>{t}</span>
            ))}
          </div>
        </div>
        <div style={{ display: "flex", borderTop: `2px solid ${night.line}`, borderBottom: `2px solid ${night.line}`, margin: "10px 0 0" }}>
          <Stat k="ISO" v="64" />
          <Stat k="ƒ" v="1.78" />
          <Stat k="SHUTTER" v="1/120" />
        </div>
        <div style={{ padding: "14px 20px 0", display: "flex", alignItems: "center", gap: 10 }}>
          <span style={{ fontSize: 16, fontWeight: 800, background: night.moon, color: "#06121F", borderRadius: 8, padding: "5px 9px" }}>VIDEO</span>
          <span style={{ fontSize: 20, fontWeight: 700 }}>4K · 60 fps · HEVC</span>
        </div>
        {/* tiny map */}
        <div style={{ margin: "16px 20px 20px", height: 132, borderRadius: 14, position: "relative", overflow: "hidden", background: "#16233A" }}>
          <svg width="100%" height="100%" viewBox="0 0 300 132" preserveAspectRatio="none" style={{ position: "absolute", inset: 0 }}>
            <path d="M0 95 Q60 70 120 88 T300 60 L300 132 L0 132 Z" fill="#1E3A5C" />
            <path d="M0 30 L300 48 M80 0 L110 132 M200 0 L180 132" stroke="#2A3A55" strokeWidth={6} />
            <path d="M0 62 Q90 40 160 58 T300 30" stroke="#33496B" strokeWidth={4} fill="none" />
          </svg>
          <div style={{ position: "absolute", left: "50%", top: 40, transform: "translateX(-50%)", width: 26, height: 26, borderRadius: 99, background: night.moon, border: "4px solid #fff", boxShadow: "0 0 0 8px rgba(90,185,252,0.3)" }} />
          <div style={{ position: "absolute", left: 14, bottom: 10, fontSize: 18, fontWeight: 700 }}>Marine Drive, Mumbai</div>
        </div>
      </div>
    </div>
  </div>
);

// ───────────── full-quality transfer ─────────────

export const TransferCard: React.FC<{ w: number }> = ({ w }) => (
  <div style={{ ...card, width: w }}>
    <div style={{ padding: "22px 24px" }}>
      <div style={{ display: "flex", alignItems: "center", gap: 12 }}>
        <Paw size={24} />
        <div style={{ fontWeight: 800, fontSize: 25 }}>12 photos, 2 videos arrived</div>
      </div>
      <div style={{ fontSize: 19, color: night.muted, fontWeight: 600, marginTop: 8 }}>From iPhone · over Wi-Fi · no cables</div>
      <div style={{ marginTop: 16, background: night.panel, border: `2px solid ${night.line}`, borderRadius: 16, padding: "14px 16px" }}>
        <div style={{ display: "flex", justifyContent: "space-between", fontSize: 20, fontWeight: 700 }}>
          <span>IMG_4821.HEIC</span>
          <span style={{ color: night.muted }}>3.24 MB → 3.24 MB</span>
        </div>
        <div style={{ height: 10, borderRadius: 99, background: night.moon, marginTop: 10 }} />
        <div style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10, fontSize: 19, fontWeight: 800, color: night.moon }}>
          <Check size={20} color={night.moon} /> Matches the phone, byte for byte
        </div>
      </div>
    </div>
  </div>
);
