# Shiki carousel: "The cat is taking questions"

Six Instagram slides (1080×1350, 4:5). A reporter asks, the cat answers with what's new. It's drawn as one 6480×1350 panorama, so things cross every slide edge: the torn paper and tape, the mic cable that runs from the press mics on slide 1 to the megaphone on slide 6 (it ducks out of the frame on the "no cable" slide), sardines swimming over (2→3), the photo that arrived flying into the gallery (3→4), a paper cloud (4→5) and paw prints walking to the end (5→6).

The copy never uses a cat's name or a keyboard shortcut: both are the user's to choose.

| # | Background | Question | Answer |
|---|---|---|---|
| 1 | felt stars | LIVE · press conference | The cat is taking questions. |
| 2 | grid paper | Can it fix what I type? In any app? | Select any text. Fixed in place. (Hinglish stays Hinglish) |
| 3 | sardines | And my iPhone photos? Full quality? No cable?? | Byte for byte. (and bite for bite.) |
| 4 | chalk clouds | Okay… and what's in the photos? | Every photo, every detail. (camera, ISO, ƒ, shutter, 4K, place, Share) |
| 5 | grid paper | What else can it do? | Name it. Then just ask. (do it for me, screenshot pile, whole web page, any screen edge, files and meetings; a "Hello, my name is: you pick" badge) |
| 6 | felt stars | When can we get it? | COMING SOON · Shiki for Windows |

## Files

- Slides to post: `ad/shiki-ad/out/carousel/slide-1.jpg` … `slide-6.jpg` (PNG copies, the panorama and a preview strip are in `out/carousel/work/`). Slide 1 is the cover.
- Code: `ad/shiki-ad/src/carousel/` (`Carousel.tsx` the layout, `Mockups.tsx` the app cards, `Backgrounds.tsx` the four papers, `parts.tsx` bubbles, tape, fonts).
- Cats: `ad/shiki-ad/public/carousel/cats/`, cut out of the reference screenshots by `ad/tools/cutout_cats.py`.

## Re-render

```
cd ad/shiki-ad
npx remotion still ShikiCarousel out/carousel/work/panorama.png
python ../tools/slice_carousel.py out/carousel/work/panorama.png out/carousel
```

`npx remotion still CarouselBgTest out/carousel/work/bg-test.png --scale=0.5` previews the four backgrounds.

## Caption

BREAKING 🎤 The cat is taking questions.

Fix text in any app, iPhone photos at full quality with no cables, and every photo's details. Name your cat, then just ask. 🐾

Coming soon for Windows. Follow for launch day 👉

#Shiki #DesktopCat #Windows #CatsOfInstagram #ComingSoon
