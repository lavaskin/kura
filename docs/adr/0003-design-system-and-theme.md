# 0003: The design system and theme

kura's look is held in place by the theme itself as much as by rules: what the design system doesn't allow mostly doesn't exist in the theme, and a check catches the rest. The rules are in [design.md](../design.md).

## Tailwind's palette and text sizes are taken out of the theme

`src/theme.css` resets `--color-*` and `--text-*` to nothing, then adds back black, white and kura's five text sizes, so `bg-red-500` or `text-2xl` generates no CSS at all. Taking them out makes the rule real: a palette colour can't slip in and quietly work. It has to be imported between Tailwind's theme and spartan's preset (`src/tailwind.css`), because a reset clears everything defined before it, and spartan's colours (`bg-background`, `text-primary`) are defined by its preset. Black and white stay because helm components use them for overlays. `src/theme.css`, `src/tailwind.css`

## spartan's token names are the theme's names

spartan's helm components are written against shadcn's tokens (`--background`, `--primary`, `--muted-foreground`). kura's colours are those tokens, set in `src/styles.css`, rather than tokens of its own mapped onto them, so there's one name for each colour, and a helm component and kura's own templates use the same utilities. The cost is spartan's naming: `primary` is kura's pink, and `accent` is spartan's hover surface, not an accent colour. `src/styles.css`

## Dark only

kura is for looking at images, which read best on a dark page. The tokens are set once on `:root`, and `<html>` has the `dark` class so helm components' `dark:` variants apply. `src/styles.css`, `src/index.html`

## Tailwind only scans `src/`

`@import 'tailwindcss/utilities.css' … source('.')` limits Tailwind's class detection to `src/`, so utility-like words in the docs, the ADRs or `AGENTS.md` don't end up in the CSS. `src/tailwind.css`

## A second check covers templates

`scripts/check-plain-css.mjs` (shared with the owner's other apps) only reads stylesheets. `scripts/check-classes.mjs` reads templates and `host` classes too, failing on a bracket value or selector, a palette colour, an off-scale text size, a `style` attribute, `@apply`, and a hex colour outside the theme's files. The palette and text sizes are already gone from the theme; the check makes using one fail loudly rather than silently do nothing. A bound class (`[class]`, `[ngClass]`) is checked by the string literals in its expression, since those are the classes it can add.

Both checks take their files from `scripts/site-files.mjs`: everything under `src/` but `src/app/ui/`, spartan's code. It's the one place that says which files are kura's own, so the two can't drift onto different folders; the shared script's copies in the other apps walk the folders themselves. `scripts/check-classes.mjs`, `scripts/check-plain-css.mjs`, `scripts/site-files.mjs`
