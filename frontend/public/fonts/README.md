# Fonts

Self-hosted webfonts for the app, declared by the `@font-face` block at the top of
`frontend/src/index.css`. All three families are licensed under the SIL Open Font License 1.1; the
licence files below travel with the fonts, as `docs/11` (assets and licensing) requires.

| File | Family | Weight | Used for | Licence |
|---|---|---|---|---|
| `dm-sans-400.woff2` | DM Sans | 400 | body text | `DM-Sans-OFL.txt` |
| `dm-sans-500.woff2` | DM Sans | 500 | medium labels | `DM-Sans-OFL.txt` |
| `dm-sans-600.woff2` | DM Sans | 600 | headings (a `font-bold` request also resolves here) | `DM-Sans-OFL.txt` |
| `bricolage-grotesque-700.woff2` | Bricolage Grotesque | 700 | page titles only, through `font-display` (D63) | `Bricolage-Grotesque-OFL.txt` |
| `bodoni-moda-700.woff2` | Bodoni Moda | 700 | the SynthCrate wordmark only (`shared/components/Wordmark.tsx`) | `Bodoni-Moda-OFL.txt` |

**Source, DM Sans and Bodoni Moda.** The After Hours engineering handoff package (2 Nov 2026), `prototype/assets/`
`font-4/5/6.ttf` (DM Sans 400/500/600) and `font-1.ttf` (Bodoni Moda 700). The family and weight
of each was read from the font's own `name` and `OS/2` tables rather than from the prototype's
CSS. The fonts are Latin subsets that include the Albanian ë/Ë and ç/Ç, plus €.

**Source, Bricolage Grotesque (D63, 2026-12-23).** The designer's repository,
https://github.com/ateliertriay/bricolage, commit `84745e5b96261ae5f8c6c856e262fe78d1d6efdd`, file
`fonts/ttf/BricolageGrotesque-Bold.ttf` (the designer's static 700, normal width). Subset once with fontTools 4.55.3 to
Latin-1, Latin Extended-A, Romanian ș/ț, € and the usual typographic marks: 326 characters, 21.6 KB. The licence file is the
repository's own and declares no Reserved Font Name.

**Conversion (DM Sans, Bodoni Moda).** A one-off `ttf -> woff2` with fontTools 4.55.3 + brotli 1.1.0 (`TTFont.flavor =
"woff2"`). Glyphs, outlines and names are unchanged, and neither licence declares a Reserved
Font Name. This is not a build step and adds no package to the repo.

**Only these faces.** `docs/03`'s type scale names DM Sans 400/500/600 and Bodoni Moda 700, so
the package's other faces (DM Sans 700, Bodoni 600/800/900) are deliberately not shipped; D63 added the headline face. Add a
face here, with its `@font-face`, only when the scale names it. `src/shared/__tests__/typography.test.tsx`
fails on any other face, on a `.ttf`/`.otf` under `public/`, or on a second consumer of the wordmark face.
