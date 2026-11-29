# Shiki paper-diorama reel

A 28 s Instagram Reel (1080×1920, 30 fps) in a cut-paper diorama style. It follows the cardstock-diorama rules (stacked matte card, cut-paper words, paper wipes, nothing fades), but it's built in Remotion, so it uses no AI video or credits. The colours are the carousel's pastels and the cats are the carousel's cats with a die-cut paper edge. The plan this came from is in `PLAN.md`.

| # | Frames | Scene | Words |
|---|---|---|---|
| 1 | 0–90 | A pop-up book opens: wall, monitor, desk and plant fold up, then the cat pops up behind the monitor | meet your / desktop cat |
| 2 | 90–210 | The cursor selects a messy line, Shiki's writing menu pops up, and the line flips over to the fixed text | select any text. → fixed in place. / in any app |
| 3 | 210–345 | A paper cable between iPhone and PC gets snipped. A photo flies across the paper sky, lands with a tick and "3.24 MB → 3.24 MB", and the shocked cat pops up | full quality. / no cable. |
| 4 | 345–450 | The photo is centred and detail tags spring out (iPhone 15 Pro, 24 mm, ISO 64, ƒ1.78, 1/120 s, 4K · 60 fps); a pin is pushed into a paper map | every photo, / every detail. |
| 5 | 450–540 | Five screenshots drop into a pile (counter 1→5), then all fly into a document | take five. / paste them all. |
| 6 | 540–630 | The cat swings on a trapeze hung from the top of the screen, then jumps to the side edge and slides down | on any edge / of your screen |
| 7 | 630–735 | Paper sound rings stack out from the cat. "hey, tidy my downloads" is typed, a cursor ticks the folders by itself, and a "HELLO my name is: you pick" badge flips on | name it. / then just ask. |
| 8 | 735–840 | The book cover swings shut: Shiki in pixel letters, then the megaphone cat and confetti | Shiki / coming soon / for Windows |

No cat name and no keyboard shortcut appear anywhere (both are the user's to choose).

## Files

- Video: `ad/shiki-ad/out/shiki-reel-paper.mp4`. The cover frame is `ad/shiki-ad/out/shiki-reel-paper-cover.png`.
- Code: `ad/shiki-ad/src/reel/`.
  - `Reel.tsx` holds the timeline, wipes and sound list.
  - `scenes.tsx` has the 8 scenes.
  - `kit.tsx` has the paper parts: cards, cut-paper words, wipes, grain.
- Paper sounds: `ad/shiki-ad/public/reel/sfx/`, made by `ad/tools/paper_sfx.py`. Music is `public/audio/music.wav`.

## Re-render

```
cd ad/shiki-ad
npx remotion render ShikiReelPaper out/shiki-reel-paper.mp4 --crf=16
npx remotion still ShikiReelPaper out/shiki-reel-paper-cover.png --frame=80
```

To move a scene, change its `from` in `beats` in `Reel.tsx`. The wipe moves with it; the sound list has absolute frames.

## Caption

Meet your desktop cat 🐾📄

It fixes your text in any app, brings iPhone photos over at full quality with no cable, and does the boring stuff when you ask.

Coming soon for Windows. Follow for launch day 👉

#Shiki #DesktopCat #Windows #PaperCraft #CatsOfInstagram #ComingSoon
