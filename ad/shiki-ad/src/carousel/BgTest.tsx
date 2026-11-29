import React from "react";
import { AbsoluteFill } from "remotion";
import { ChalkClouds, FeltStars, GridStars, Sardines } from "./Backgrounds";

// Preview of the four pattern papers, each one Instagram slide (1080×1350) wide.
export const BgTest: React.FC = () => {
  const all = [GridStars, ChalkClouds, FeltStars, Sardines];
  return (
    <AbsoluteFill style={{ flexDirection: "row" }}>
      {all.map((Bg, i) => (
        <div key={i} style={{ position: "relative", width: 1080, height: 1350, overflow: "hidden" }}>
          <Bg w={1080} h={1350} />
        </div>
      ))}
    </AbsoluteFill>
  );
};
