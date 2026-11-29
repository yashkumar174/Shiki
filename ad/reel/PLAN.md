# Shiki paper-diorama reel: plan (agreed, nothing built yet)

## About the cardstock-diorama skill

The repo (sadekxD/cardstock-diorama-myth) generates **AI video**:
- Seedance clips, Nano Banana images and ElevenLabs narration, all through a paid **Unsora** account.
- Unsora isn't connected here, and the Higgsfield image tool has 0 credits.
- It's built for narrated myths (gods, wolves, heroes), not product demos.
- AI video can't draw Shiki's real screens accurately.
- The repo has no licence.

Its **style rules** are excellent and free to borrow, so the proposal is to **rebuild the look in Remotion** (like the carousel), following those rules:
- **Medium:** stacked sheets of matte cardstock with cut edges and soft contact shadows, fine paper grain and a light vignette. No gloss, smoke, fog or blur.
- **Palette:** a 3-colour budget (ground / accent / void, about 45/35/20). Shadows are never pure black, highlights never pure white.
- **Paper logic:** the sky is stacked bands, the sun a flat disc, sparks punched confetti, water stacked wavy cards.
- **Composition:** a small hero in the centre of a big symmetrical set, with layers that move at different depths (parallax).
- **Transitions:** "paper wipes", where the camera rushes into a flat sheet of card that fills the frame and the next scene opens on the same colour. No crossfades, no morphs: things change by peeling and re-stacking one layer at a time.
- **Words:** only as physical cut-paper letters standing in the set.

## Format

- 1080×1920 (Reels), 30 fps, about **28 s**. A 16:9 cut can follow from the same parts.
- No voiceover. Cut-paper words carry it, with paper sounds (snap, rustle, pop, whoosh) on every move, over a music bed.
- The cat: the cut-out ginger cat from the carousel, given a white die-cut paper edge so it looks like a cardstock figure. Same cat as the carousel, so the two posts belong together.
- Copy rules: no cat name, no keyboard shortcuts.

## Beats (each scene ends on a paper wipe into the next)

| # | Time | The diorama | Cut-paper words |
|---|---|---|---|
| 1 | 0.0–3.0 | **Pop-up book opens.** A paper desk with a monitor rises out of the fold, layer by layer. The cat pops up from behind the monitor. | **meet your desktop cat** |
| 2 | 3.0–7.0 | **Writing help.** A paper strip of messy text sits on the monitor ("i will send u the file tomorow"). The cat's paw taps it, and the strip flips over like a card to the fixed text. | **select any text. fixed in place.** |
| 3 | 7.0–11.5 | **Phone to PC, no cable.** A paper iPhone on the left, the PC on the right, a sky of stacked paper cloud bands between them. A paper photo sails across on a dotted arc and lands without a wire. A punched-out tick appears. | **full quality. no cable.** |
| 4 | 11.5–15.0 | **Photo details.** The photo unfolds like a pop-up card. Paper tabs spring out: camera, ISO, ƒ, shutter, 4K, and a map pin stuck through the paper. | **every photo, every detail** |
| 5 | 15.0–18.0 | **Screenshot pile.** Paper screenshots drop onto the desk one by one into a pile, then fan out and slide into a document together. | **take five. paste them all.** |
| 6 | 18.0–21.0 | **Lives on any edge.** The cat swings on a paper trapeze hung from the top of the monitor, then slides down its side. | **on any edge of your screen** |
| 7 | 21.0–24.5 | **Just ask.** Paper sound-wave arcs ripple out from the cat. A paper cursor clicks through the screen by itself. A "HELLO my name is: you pick" badge flips on. | **name it. then just ask.** |
| 8 | 24.5–28.0 | **End.** The camera cranes up to a top-down view of the whole diorama. The pop-up book folds closed, and its cover reads in cut-paper letters. | **SHIKI · coming soon · for Windows** |

**Pace:** something moves every 0.5–1 s. Each scene has 2–3 small events (a pop, a flip, a landing), so it never sits still. The camera always drifts (a slow push or parallax pan) and never fully stops.

## Palette options (pick one)

- **A. Night shift (recommended).** Ink blue ground #1E2A44, cream card #F1E6CF, amber accent #F2C14E (moonlight blue #5AB9FC for UI bits only). On-brand with the app.
- **B. Carousel pastel.** Sky blue #8DB9E2, cream #FFF7E6, pink #E0157A. Matches the carousel post.
- **C. Warm craft.** Kraft brown #C9A27A, cream #F4EBDD, red #D64933. The classic paper-craft look.

## Sound

- Music: reuse `public/audio/music.wav` (36 s), or make a new bed.
- Paper sound effects: there are whoosh, pop and click sounds already. Paper-specific ones (rustle, card flip, snap) would be made or found.
- Peaks kept under 0 dB.

## Output

- `ad/shiki-ad/out/shiki-reel-paper.mp4`, plus a cover frame and a short caption.
- Code goes in `ad/shiki-ad/src/reel/`, registered as `ShikiReelPaper`.

## Decisions (agreed)

1. **Rebuild the look in Remotion.** No AI video and no credits.
2. **Carousel pastel palette:** sky blue #8DB9E2, cream #FFF7E6, pink #E0157A. Ink #16161C for outlines, a touch of yellow #FFD23F for sparks. The app's dark cards only where a screen shows.
3. **About 28 s**, all 8 scenes.
