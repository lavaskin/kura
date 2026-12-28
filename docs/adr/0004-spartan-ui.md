# 0004: spartan/ui

kura's components come from spartan/ui: accessible behaviour from its brain primitives (`@spartan-ng/brain`, on npm), and their styles from its helm components, copied into the repo.

## spartan/ui, not PrimeNG

PrimeNG 22 and later, and the `@primeuix` packages and `primeicons` past their last MIT versions, need a paid licence, so a new project on PrimeNG would start pinned to a version that only gets security fixes. spartan/ui is MIT, built on Tailwind and Angular's CDK, and its styles are plain Tailwind classes in files kura owns, which fit a design system built on Tailwind's theme. It's also the first library the owner's other apps are trying as their way off PrimeNG. Angular Material is ruled out by the owner.

## Helm components live in `src/app/ui/` and come from the CLI

`components.json` tells spartan's CLI to put helm components in `src/app/ui/<name>/`, importable as `@spartan-ng/helm/<name>` (paths in `tsconfig.json`), in its `vega` style. To add one:

```sh
npm install --no-save @spartan-ng/cli
npx ng g @spartan-ng/cli:ui <name>
```

then delete the comments it came with ([0001](0001-no-code-comments.md)), and the `.nx/` folder it leaves. The CLI isn't a dev dependency, since it brings Nx and much else with it for something run once per component. It adds a path to `tsconfig.json`; it also adds `src/app/ui/**` to `tsconfig.app.json`'s `include`, which `src/**/*.ts` already covers, so take that out. `components.json`, `tsconfig.json`

## Helm components are spartan's code, not kura's templates

They're full of bracket values and selectors (`rounded-[min(var(--radius-md),10px)]`, `[&_ng-icon]:shrink-0`), which kura's templates may not use. They're kept as spartan writes them, so updating one is copying it again, and the design system checks skip `src/app/ui/`. A change to how a component looks everywhere is made in its file there, not with classes on each use, and made again whenever that component is copied again. kura has six:

- **No focus restore on autocomplete popovers** (`restoreFocus: false` in `provideBrnPopoverDefaultOptions`). `BrnAutocomplete` keeps focus in the input the whole time (`aria-activedescendant`, with `mousedown` prevented on items), so the popover's default `restoreFocus: true` only moves focus back to the input after its close animation finishes—undoing a blur from Escape right after Enter, or a click elsewhere on the page. `src/app/ui/autocomplete/src/lib/hlm-autocomplete.ts`

- **The destructive variant's fainter tints** in the button and the badge (`dark:bg-destructive/10`, and `/15` hovered), which keep its text readable ([0003](0003-design-system-and-theme.md)).
- **Taller rows and fields at phone width** (`max-md:py-2.5` on the dropdown menu's items, checkboxes and radios and the autocomplete's items, `max-md:h-10` on the input and the input group), so each is 40px tall where it's tapped ([design.md](../design.md#phones)). The button and the toggle have sizes of their own for that (`lg`, `icon-lg`), chosen where they're used, but these have none, and a size chosen at each use of a menu item would be the one-by-one restyling this rule is against. `src/app/ui/dropdown-menu/`, `src/app/ui/autocomplete/src/lib/hlm-autocomplete-item.ts`, `src/app/ui/input/`, `src/app/ui/input-group/`
- **Keyboard-only focus highlight on dropdown items** (`focus-visible:` instead of `focus:` on the dropdown menu's items, checkboxes, radios and shortcuts). Angular CDK's `CdkMenuTrigger` focuses the first item whenever a menu opens by click or tap, so `focus:bg-accent` painted the first item as highlighted before hovering and for the whole time a menu stayed open on a phone, making it look selected in the library switcher and sort menus. `focus-visible:` keeps the highlight for keyboard navigation and leaves hover for the mouse. `src/app/ui/dropdown-menu/`
- **Wrapping button labels** (`wrap` on `HlmButton`), so a button holding a long tag name (a suggestion chip) wraps inside a narrow panel instead of overflowing, while keeping its size's minimum height at both desktop and phone widths. `src/app/ui/button/src/lib/hlm-button.ts`
- **A size for the dialog's title** (`text-lg`), which spartan's `vega` style gives an alert dialog's title but not a dialog's, so both kinds have the size [design.md](../design.md) gives a dialog's title. `src/app/ui/dialog/src/lib/hlm-dialog-title.ts`

## A dialog whose request is under way can't be closed

A dialog closed while its request runs would drop the answer: a delete that went through would leave its images in the grid with nothing to undo, a refusal would never be seen, and a library added after Cancel would still open its page. So a dialog that closes on its answer sends its request through `injectDialogRequest`, which holds it open until the answer comes, and disables Cancel while it's `busy`. spartan has no way to say that for a while only: `disableClose` is fixed as the dialog opens, and its own × closes whatever that says. So the hold stops Escape and every click (the ×, the page behind, a right or middle click there) at the document, before spartan or the CDK hears them. `src/app/shared/dialog-request.ts` (`injectDialogRequest`)

## Going back closes a dialog, but doesn't lose its answer

The browser's Back can't be held: the CDK closes every dialog as the page changes, whatever its request is doing, and a dialog left open over another page would be worse. So a dialog opened with `injectRequestDialog` gives whoever opened it the request's answer, not what the dialog closed with, waiting for it when Back closed the dialog first: an image deleted from the viewer leaves the grid Back went to. The page may have changed by then, so what's done with the answer checks it's still for the library shown, and nothing opens a page once its own has been left. `src/app/shared/dialog-request.ts` (`injectRequestDialog`), `src/app/pages/image/image.page.ts` (`delete`), `src/app/pages/library/grid-edits.ts` (`delete`)

## A tag's delete and merge close their dialog before their request

They ask with `BigChangeDialog`, the shared yes or no question, which closes on the answer, and the page sends the request, as it does for the other big changes. Unlike a dialog held open by `injectDialogRequest`, the page can be used, and left, while the request runs, and a refusal that comes after it's left isn't shown. So saving, merging and deleting a tag share one state on its page, and none starts while another runs. Delete says it can't be used then with `aria-disabled`, not `disabled`: the dialog gives it the focus back as it closes, and a disabled button would lose it. On the tags page the row's button is disabled, since `RemovalFocus` moves the focus on or back there. `src/app/components/big-change-dialog/big-change-dialog.ts`, `src/app/pages/tag/tag.page.ts` (`changing`), `src/app/pages/tags/tags.page.ts` (`delete`)

## `cn`, not clsx and tailwind-merge

The helm components merge classes with `cn`, a single compiled package that replaces clsx and tailwind-merge, so neither is a dependency. `src/app/ui/utils/src/lib/hlm.ts`

## `provideSpartanHlm()` is in the app's providers

Angular's CDK draws overlays in the browser's top layer (`usePopover`), which puts dialogs and menus above any fixed element, toasts included. spartan's `provideSpartanHlm()` turns that off, as its helm components expect. `src/app/app.config.ts`
