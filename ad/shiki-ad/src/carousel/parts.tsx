import React from "react";
import { Img, random, staticFile } from "remotion";
import { loadFont as loadGrand } from "@remotion/google-fonts/Grandstander";
import { loadFont as loadManrope } from "@remotion/google-fonts/Manrope";
import { loadFont as loadPixel } from "@remotion/google-fonts/PixelifySans";

export const fun = loadGrand("normal", { weights: ["600", "800", "900"], subsets: ["latin"] }).fontFamily;
export const ui = loadManrope("normal", { weights: ["500", "600", "700", "800"], subsets: ["latin"] }).fontFamily;
export const pixel = loadPixel("normal", { weights: ["600", "700"], subsets: ["latin"] }).fontFamily;

export const SLIDE_W = 1080;
export const SLIDE_H = 1350;

// Shiki's own night-shift look, for the app mock-ups stuck onto the pages
export const night = {
  ink: "#0A0D14",
  card: "#141A27",
  panel: "#0E121B",
  line: "#222B3C",
  text: "#E9EDF3",
  muted: "#9AA5B8",
  moon: "#5AB9FC",
  deep: "#1971C2",
  amber: "#F2C14E",
};
export const pink = "#E0157A";

type Box = { x: number; y: number; w?: number; h?: number; rot?: number; z?: number };

export const At: React.FC<Box & { children: React.ReactNode; style?: React.CSSProperties }> = ({
  x, y, w, h, rot = 0, z, children, style,
}) => (
  <div
    style={{
      position: "absolute", left: x, top: y, width: w, height: h, zIndex: z,
      transform: rot ? `rotate(${rot}deg)` : undefined, transformOrigin: "50% 50%", ...style,
    }}
  >
    {children}
  </div>
);

/** A cut-out cat photo with a soft contact shadow. */
export const Cat: React.FC<Box & { src: string; flip?: boolean }> = ({ src, x, y, w, rot, z, flip }) => (
  <At x={x} y={y} w={w} rot={rot} z={z}>
    <Img
      src={staticFile(`carousel/cats/${src}.png`)}
      style={{
        width: "100%", display: "block",
        transform: flip ? "scaleX(-1)" : undefined,
        filter: "drop-shadow(0 14px 18px rgba(20,16,30,0.35)) drop-shadow(0 2px 3px rgba(20,16,30,0.25))",
      }}
    />
  </At>
);

/** Small hand-drawn microphone icon. */
export const MicIcon: React.FC<{ size?: number; color?: string }> = ({ size = 28, color = "#1A1A1F" }) => (
  <svg width={size} height={size} viewBox="0 0 24 24">
    <rect x="8" y="2" width="8" height="13" rx="4" fill={color} />
    <path d="M5 11a7 7 0 0 0 14 0" fill="none" stroke={color} strokeWidth="2.2" strokeLinecap="round" />
    <path d="M12 18v4M8 22h8" stroke={color} strokeWidth="2.2" strokeLinecap="round" />
  </svg>
);

/** The reporter's question: a white comic bubble with a mic tag. */
export const Question: React.FC<Box & { text: React.ReactNode; tail?: "left" | "right" | "down-left" | "down-right"; size?: number }> = ({
  x, y, w = 520, rot = -2, z = 30, text, tail = "down-left", size = 46,
}) => {
  const tailStyle: React.CSSProperties =
    tail === "down-left" ? { left: 70, bottom: -38 } :
    tail === "down-right" ? { right: 70, bottom: -38, transform: "scaleX(-1)" } :
    tail === "left" ? { left: -40, top: 60, transform: "rotate(90deg)" } :
    { right: -40, top: 60, transform: "rotate(-90deg) scaleX(-1)" };
  return (
    <At x={x} y={y} w={w} rot={rot} z={z}>
      <div style={{ position: "relative", filter: "drop-shadow(0 10px 0 rgba(20,16,30,0.18))" }}>
        <div
          style={{
            background: "#fff", border: "5px solid #16161C", borderRadius: 44,
            padding: "22px 34px 26px", fontFamily: fun, fontWeight: 800, fontSize: size,
            lineHeight: 1.08, color: "#16161C",
          }}
        >
          <div style={{ display: "flex", alignItems: "center", gap: 10, fontFamily: ui, fontWeight: 800, fontSize: 20, letterSpacing: 3, color: "#7A7684", marginBottom: 8 }}>
            <MicIcon size={24} color="#E0157A" /> REPORTER
          </div>
          {text}
        </div>
        <svg width={64} height={44} viewBox="0 0 64 44" style={{ position: "absolute", ...tailStyle }}>
          <path d="M6 0 L4 40 L52 0 Z" fill="#fff" stroke="#16161C" strokeWidth={5} strokeLinejoin="round" />
          <rect x={0} y={-6} width={64} height={9} fill="#fff" />
        </svg>
      </div>
    </At>
  );
};

/** Washi tape strip. */
export const Tape: React.FC<Box & { color?: string; stripes?: boolean }> = ({ x, y, w = 220, h = 54, rot = -8, z = 40, color = "#FFB3D1", stripes }) => (
  <At x={x} y={y} w={w} h={h} rot={rot} z={z}>
    <div
      style={{
        width: "100%", height: "100%", background: color, opacity: 0.86,
        backgroundImage: stripes ? "repeating-linear-gradient(45deg, rgba(255,255,255,0.45) 0 10px, transparent 10px 22px)" : undefined,
        clipPath: "polygon(0 6%, 4% 0, 8% 8%, 12% 0, 100% 0, 97% 12%, 100% 25%, 96% 40%, 100% 55%, 97% 72%, 100% 88%, 96% 100%, 0 100%, 3% 82%, 0 66%, 4% 50%, 0 34%, 3% 18%)",
        boxShadow: "0 2px 4px rgba(0,0,0,0.12)",
      }}
    />
  </At>
);

/** Keyboard keycap. */
export const Key: React.FC<{ children: React.ReactNode }> = ({ children }) => (
  <div
    style={{
      fontFamily: ui, fontWeight: 800, fontSize: 40, color: "#16161C", background: "#fff",
      border: "4px solid #16161C", borderRadius: 18, padding: "10px 24px 14px",
      boxShadow: "0 8px 0 #16161C", lineHeight: 1,
    }}
  >
    {children}
  </div>
);

/** A torn-paper clip path along the left edge of a box (jag amplitude a, at depth d). */
export const tornLeft = (seed: string, h: number, d: number, a: number, wTotal: number) => {
  const pts: string[] = [`${wTotal}px 0px`, `${wTotal}px ${h}px`];
  const steps = Math.ceil(h / 22);
  const left: string[] = [];
  for (let i = steps; i >= 0; i--) {
    const y = Math.min((i * h) / steps, h);
    const x = d + (random(`${seed}-${i}`) - 0.5) * 2 * a + Math.sin(i * 0.6) * a * 0.4;
    left.push(`${x.toFixed(1)}px ${y.toFixed(1)}px`);
  }
  return `polygon(${[...pts, ...left].join(",")})`;
};

/** Shiki's own pixel wordmark. */
export const Wordmark: React.FC<{ size?: number; color?: string }> = ({ size = 72, color = "#fff" }) => (
  <span style={{ fontFamily: pixel, fontWeight: 700, fontSize: size, color, letterSpacing: 2, lineHeight: 1 }}>Shiki</span>
);
