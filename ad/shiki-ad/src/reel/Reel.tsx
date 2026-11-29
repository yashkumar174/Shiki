import React from "react";
import { AbsoluteFill, Sequence, interpolate, staticFile } from "remotion";
import { Audio } from "@remotion/media";
import { C, PaperFinish, Wipe } from "./kit";
import { S1Open, S2Write, S3Send, S4Detail, S5Pile, S6Edge, S7Ask, S8End } from "./scenes";

// Shiki paper-diorama reel: 1080×1920, 30 fps, 28 s. Eight cut-paper scenes joined by
// paper wipes. Timings live in this one table; nudge a cut and the wipe and sounds move.

export const REEL_LEN = 840;

const beats = [
  { C: S1Open, from: 0 },
  { C: S2Write, from: 90 },
  { C: S3Send, from: 210 },
  { C: S4Detail, from: 345 },
  { C: S5Pile, from: 450 },
  { C: S6Edge, from: 540 },
  { C: S7Ask, from: 630 },
  { C: S8End, from: 735 },
];

// the sheet that wipes in is the colour the next scene opens on
const wipes: { kind: "slide" | "up" | "rush"; color: string }[] = [
  { kind: "slide", color: C.sky },
  { kind: "rush", color: C.skyPale },
  { kind: "up", color: C.cream },
  { kind: "slide", color: C.pinkSoft },
  { kind: "rush", color: C.sky },
  { kind: "up", color: C.cream },
  { kind: "rush", color: C.pinkSoft },
];

type Sfx = [frame: number, name: string, vol?: number];
const P = (n: string) => `reel/sfx/${n}.wav`;
const S = (n: string) => `sfx2/${n}.wav`;

const sfx: Sfx[] = [
  // 1 · book pops open
  [2, P("paper-snap"), 0.5], [9, P("paper-snap"), 0.55], [15, P("paper-snap"), 0.5], [21, P("paper-snap"), 0.45],
  [30, S("pop"), 0.45], [36, P("paper-flip"), 0.35], [44, P("paper-flip"), 0.4],
  // 2 · writing help
  [92, P("paper-snap"), 0.5], [96, P("paper-flip"), 0.3], [116, P("paper-slide"), 0.25], [134, S("pop"), 0.4],
  [147, S("click"), 0.55], [154, P("paper-flip"), 0.6], [170, S("sparkle"), 0.35], [164, P("paper-flip"), 0.35],
  // 3 · phone to PC
  [213, P("paper-snap"), 0.5], [218, P("paper-snap"), 0.5], [234, P("paper-snap"), 0.7], [236, P("paper-tap"), 0.4],
  [250, S("whoosh2"), 0.3], [292, P("paper-tap"), 0.6], [298, S("ding"), 0.35], [302, S("pop"), 0.3], [308, S("pop"), 0.4],
  // 4 · details
  [347, P("paper-snap"), 0.5], [357, P("paper-snap"), 0.4], [361, P("paper-snap"), 0.4], [365, P("paper-snap"), 0.4],
  [369, P("paper-snap"), 0.4], [373, P("paper-snap"), 0.4], [395, P("paper-flip"), 0.4], [417, P("paper-tap"), 0.6],
  // 5 · screenshot pile
  [456, "sfx/shutter-modern.wav", 0.2], [460, P("paper-tap"), 0.5], [467, P("paper-tap"), 0.5], [474, P("paper-tap"), 0.5],
  [481, P("paper-tap"), 0.5], [488, P("paper-tap"), 0.55], [496, P("paper-slide"), 0.35], [504, S("whoosh-fast"), 0.3],
  // 6 · any edge
  [542, P("paper-snap"), 0.5], [590, S("whoosh3"), 0.3], [600, P("paper-slide"), 0.4],
  // 7 · just ask
  [632, S("pop"), 0.35], [636, P("paper-snap"), 0.4], [641, P("paper-snap"), 0.4], [646, P("paper-snap"), 0.4],
  [644, S("pop"), 0.35], [670, P("paper-snap"), 0.4], [686, S("click"), 0.5], [696, S("click"), 0.5], [706, S("click"), 0.5],
  [710, P("paper-flip"), 0.5],
  // 8 · the end
  [748, P("paper-tap"), 0.8], [757, P("paper-snap"), 0.5], [769, S("sparkle"), 0.4], [777, P("paper-flip"), 0.4], [781, S("meow"), 0.5],
];

const Sound: React.FC<{ at: number; src: string; vol: number }> = ({ at, src, vol }) => (
  <Sequence from={at} durationInFrames={60} layout="none">
    <Audio src={staticFile(src)} volume={vol} />
  </Sequence>
);

export const PaperReel: React.FC = () => {
  const cuts = beats.map((b) => b.from).concat(REEL_LEN);
  return (
    <AbsoluteFill style={{ background: C.cream }}>
      {beats.map(({ C: Scene, from }, i) => {
        const len = cuts[i + 1] - from;
        return (
          <Sequence key={i} from={from} durationInFrames={len} premountFor={15}>
            <Scene len={len} />
          </Sequence>
        );
      })}
      {wipes.map((w, i) => (
        <Wipe key={i} at={cuts[i + 1]} kind={w.kind} color={w.color} />
      ))}
      <PaperFinish />
      {/* sound: a music bed, a paper slide under every wipe, and a sound on every move */}
      <Audio
        src={staticFile("audio/music.wav")}
        volume={(f) => interpolate(f, [0, 8, REEL_LEN - 40, REEL_LEN - 2], [0, 0.5, 0.5, 0], { extrapolateLeft: "clamp", extrapolateRight: "clamp" })}
      />
      {cuts.slice(1, -1).map((c) => <Sound key={`w${c}`} at={c - 9} src={P("paper-slide")} vol={0.55} />)}
      {sfx.map(([at, src, vol], i) => <Sound key={i} at={at} src={src} vol={vol ?? 0.5} />)}
    </AbsoluteFill>
  );
};
