# 0003: The design system and theme

kura's look is held in place by the theme itself as much as by rules: what the design system doesn't allow mostly doesn't exist in the theme, and a check catches the rest. The rules are in [design.md](../design.md).

## Tailwind's palette and text sizes are taken out of the theme

`src/theme.css` resets `--color-*` and `--text-*` to nothing, then adds back black, white and kura's five text sizes, so `bg-red-500` or `text-2xl` generates no CSS at all. Taking them out makes the rule real: a palette colour can't slip in and quietly work. It has to be imported between Tailwind's theme and spartan's preset (`src/tailwind.css`), because a reset clears everything defined before it, and spartan's colours (`bg-background`, `text-primary`) are defined by its preset. Black and white stay because helm components use them for overlays. The ten colours a tag category chooses from are kura's own tokens, which spartan's preset doesn't map, so `src/theme.css` maps them after the reset (`--color-tag-orange: var(--tag-orange)`, in `@theme inline` so the utility reads the token rather than a copy of its value). They're named for the colour rather than for a category, since each library has categories of its own. `src/theme.css`, `src/tailwind.css`

## spartan's token names are the theme's names

spartan's helm components are written against shadcn's tokens (`--background`, `--primary`, `--muted-foreground`). kura's colours are those tokens, set in `src/styles.css`, rather than tokens of its own mapped onto them, so there's one name for each colour, and a helm component and kura's own templates use the same utilities. The cost is spartan's naming: `primary` is kura's pastel red, and `accent` is spartan's hover surface, not an accent colour. `src/styles.css`

## Destructive is a lighter red on fainter tints than spartan's

A delete button and the destructive badge are destructive text on a tint of the same red, so the tint lowers the text's contrast as well as colouring the surface under it. spartan's dark theme tints them at 20%, and 30% hovered, and no red deeper than primary keeps 4.5:1 on that hovered over a popover, where a dialog's Delete is: even at 0.70 lightness it's 3.76:1. Fainter tints alone aren't enough either: a red at 0.64 lightness is 4.07:1 hovered over a popover at 15%. So both change. `--destructive` is `oklch(0.7 0.19 29)`, as much chroma as sRGB has at that lightness and hue, still clearly deeper and more saturated than primary (`oklch(0.8 0.1 22)`), and the tints are 10%, and 15% hovered: a step as visible as the outline button's hover. It keeps 4.96:1 at worst (hovered over a popover), and 5.14:1 as plain text on `muted`. The tints are kura's change to spartan's button and badge ([0004](0004-spartan-ui.md)). `src/styles.css` (`--destructive`), `src/app/ui/button/src/lib/hlm-button.ts` (`buttonVariants`), `src/app/ui/badge/src/lib/hlm-badge.ts` (`badgeVariants`)

## Dark only

kura is for looking at images, which read best on a dark page. The tokens are set once on `:root`, and `<html>` has the `dark` class so helm components' `dark:` variants apply. `src/styles.css`, `src/index.html`

## The mark is ク in a storehouse, drawn as paths

kura's mark is a storehouse, which is what *kura* means, with ク, the katakana for "ku", cut out of it. The word's own kanji, 蔵, has too many strokes: they blur together at 16px in a browser tab, where ク's two still read. The roof's curve and upturned eaves are what make it a Japanese storehouse rather than any app's home icon. One padding, 3 of the icon's 32 units, goes from the tile's edges to the house and from ク to the house's walls and floor, so a change to either shape keeps it. ク is drawn as strokes in `public/favicon.svg`, not text in a font: as text it would depend on a Japanese font being installed, and look different in each browser or not show at all. One file is both the tab's icon and the top bar's mark, so the two can't drift apart. An SVG shown as an image can't read the page's CSS variables, so its two colours are primary's and `primary-foreground`'s values written in hex: they change when those tokens do. `public/favicon.svg`, `src/app/app.html`, `src/styles.css`

## The installed app's icons are rendered from the mark and committed

Installing kura from the browser takes its name and icons from `public/manifest.webmanifest`. Its icons are `favicon.svg` and PNGs of it at 192 and 512 pixels (`public/icons/`), for a browser that won't rasterise an SVG for an app icon. `npm run icons` makes the PNGs by screenshotting `favicon.svg` in Playwright's Chromium with a transparent background, so they look exactly as the SVG does in a browser, rounded corners and all, rather than as another renderer draws it.

An iPhone uses none of those for a favorite in Safari or for the home screen: it wants a PNG of its own, `public/apple-touch-icon.png`, and without one shows a letter. `npm run icons` renders it from `favicon.svg` too, but with the tile's corners square and nothing transparent, since iOS rounds an icon's corners itself and fills what's transparent with a colour of its own, which would show at the corners. It's at the site's root because that's where iOS looks when it doesn't go by the page's link, and one size, 180 pixels, is enough, since iOS scales it down.

The PNGs are committed rather than made by the build, since the deploy's build has no Chromium: run `npm run icons` again whenever the mark changes. A manifest can't read the page's CSS variables either, so its `theme_color` and `background_color`, and `index.html`'s `theme-color`, are the `--background` token written in hex, so the app window's title bar is the page's colour: they change when the token does. `public/manifest.webmanifest`, `public/apple-touch-icon.png`, `scripts/render-icons.mjs`, `src/index.html`

## Tailwind only scans `src/`

`@import 'tailwindcss/utilities.css' … source('.')` limits Tailwind's class detection to `src/`, so utility-like words in the docs, the ADRs or `AGENTS.md` don't end up in the CSS. `src/tailwind.css`

## A second check covers templates

`scripts/check-plain-css.mjs` (shared with the owner's other apps) only reads stylesheets. `scripts/check-classes.mjs` reads templates and `host` classes too, failing on a bracket value or selector, a palette colour, an off-scale text size, a `style` attribute, `@apply`, and a hex colour outside the theme's files. The palette and text sizes are already gone from the theme; the check makes using one fail loudly rather than silently do nothing. A bound class (`[class]`, `[ngClass]`) is checked by the string literals in its expression, since those are the classes it can add. Classes kept in a TypeScript constant (`src/app/shared/tags.ts`) aren't checked: nothing about a string there says it's a class list, so the check would have to guess, and fail on ordinary text.

Both checks take their files from `scripts/site-files.mjs`: everything under `src/` but `src/app/ui/`, spartan's code. It's the one place that says which files are kura's own, so the two can't drift onto different folders; the shared script's copies in the other apps walk the folders themselves. `scripts/check-classes.mjs`, `scripts/check-plain-css.mjs`, `scripts/site-files.mjs`
