---
name: delete-comment
description: Go through the code comments still in this repo (or a folder of it), sort each into tautology, stale, excuse or decision record, delete them, move the decisions into ADRs, file tickets for the hacks the excuses covered, and lower the comment ratchet's baseline. Use when asked to delete, clean up or sort comments, to run /delete-comment, or when `npm run check:comments` fails.
---

# Delete comments

The repo has no code comments: code says what it does, and a decision behind it lives in an ADR (`docs/adr/`). `npm run check:comments` (`scripts/check-comments.mjs`) holds the line in CI with a ratchet: `scripts/comment-baseline.json` lists how many comments each file still has, and the check fails when a file has more than that, or fewer than that without the baseline being lowered. This skill is how the files still in the baseline get emptied.

## When the check fails

- **"over its N" or "it had none":** a change added comments. Delete them, sorting each as below: a decision goes to an ADR and an excuse gets a ticket. Never raise the baseline: `--update` only ever lowers it.
- **"under its baseline":** comments were deleted. Run `npm run check:comments -- --update` and commit the baseline with the change.
- **A file was moved or renamed:** its baseline entry doesn't follow it, so the new path counts as a new file. Empty it of comments as part of the move.

## What the check counts, and what's allowed

It reads every file git knows (tracked or new, not ignored), except `public/`: `//`, `/* */` and JSDoc in TS and JS (including HTML comments in inline `template:` strings and CSS comments in inline `styles:`), `<!-- -->` in HTML, comments in SCSS and CSS, `//` and `/* */` in JSON, and `#` in shell, YAML and Python (and Python docstrings). Comments on consecutive lines count as one. C# is the `check-comments` action's (`AGENTS.md`, Comments and ADRs).

Not counted, and left alone (ADR 0001 says why):

- `Not Tailwind: <why>` in a stylesheet or a component's `styles`: `npm run check:css` only skips a stylesheet rule with one over it (`docs/design.md`). Anywhere else it counts.
- Tool directives: `@ts-expect-error`, `prettier-ignore`, `@vitest-environment`, `/// <reference`, shebangs and `shellcheck` (`TOOL_DIRECTIVES` in the script). `@ts-ignore` and `@ts-nocheck` count: turn one into `@ts-expect-error`, or fix the type.

## The pass

1. **Pick the scope.** `npm run check:comments -- --list [path-prefix]` prints every counted comment as `file:line: preview`. `jq -r 'to_entries | sort_by(-.value)[] | "\(.value) \(.key)"' scripts/comment-baseline.json` shows where most are left.
2. **Sort every comment,** reading each file in full first, since a comment's category depends on the code around it:

   | Category | Meaning | Action |
   |---|---|---|
   | Tautology | Repeats what the code shows (names, types, obvious flow), or is a section label | Delete |
   | Stale | Names code, files or behaviour that's no longer true. Grep for what it names before deciding | Delete |
   | Excuse | Explains away a hack: a workaround, "for now", a known limitation, a hard-coded value or duplication, a timing hack, a cast hiding a type mismatch | Delete, and file a ticket to fix the hack |
   | Decision record | Why the code is this way when the obvious alternative would be wrong: a browser or library quirk, an API contract, a security reason, units or time zones, an ordering or caching reason. Deleting the oddity without knowing it would cause a bug | Move into an ADR, then delete |

   - When unsure between tautology and decision record, it's a decision record.
   - A field comment with a fact the code can't show (units, what `null` means, what the API sends) is a decision record. One that restates the name is a tautology.
   - **A comment saying which real bug a test guards against** (`docs/testing.md`) goes into the test's name instead: `it('… (regression: <what went wrong>)', …)`.
3. **Delete only comments.** No renames, reformatting or code changes, apart from regression test names. Don't leave two blank lines in a row, or a blank line just inside `{ }`, where a comment was. For a big pass, split the files into batches by folder and give each to a subagent with these rules, telling them to edit only their own files, not to touch git and not to run builds or tests. Have each write its excuses and decisions to a report for you to collect.
4. **Decision records into ADRs** (`docs/adr/`, the format is in `docs/adr/README.md`). Group them by topic: add to the ADR that already covers the topic, or start a new numbered one. Write each decision so it stands alone without the code beside it, with every fact the comment had, naming the files and symbols it's about.
5. **Excuses into tickets,** following the board's rules for tickets: type Task, label `tech debt`. Small ones are bundled by priority into one "Tech debt: …" ticket each, and anything around 2 points or more gets its own. Each item says where the hack is, what it does, and what a proper fix involves.
6. **Lower the baseline:** `npm run check:comments -- --update`, then `npm run check:comments` to confirm.
7. **Check nothing broke:** `npm run build`, `npm test -- --watch=false`, `npm run check:css` and `npx tsc -p e2e`, plus `npm run e2e` when e2e files changed.

## Counting what's left

`jq '[.[]] | add' scripts/comment-baseline.json` is the number of comments left, and `npm run check:comments -- --list | wc -l` the same from the files.
