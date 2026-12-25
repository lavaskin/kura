# Working on kura

The rules for tickets, branches, pull requests, changelogs and releases. How to build and test kura, its code style and its design rules are in `AGENTS.md` and `docs/`.

## Tickets

Every ticket is an issue in this repo, on the [Kura board](https://github.com/users/lavaskin/projects/5). No sub-issues.

- **Creating one:** `gh issue create -R lavaskin/kura --title … --type <Bug|Feature|Task> --body-file … --assignee @me --project "Kura"`, plus `--milestone "<title>"` when it's part of a phase ([below](#milestones)). `--project` must be the board's title exactly, or it fails and creates nothing. Then set its Status (Todo, or Backlog if specced as later work), Size and Priority ([below](#the-board)) — `gh issue create --project` adds the card with no Status.
- **Blocked by:** deciding what a ticket is blocked by is part of speccing it: whether it needs another ticket's work first, and whether any existing ticket needs its work. Blocked means it can't be built yet, because it needs code or data the other ticket adds. Two tickets that only change the same files aren't blocked: the second stacks its pull request on the first's branch ([below](#branches)). Record it in the ticket's Relationships: `gh api -X POST repos/lavaskin/kura/issues/<blocked>/dependencies/blocked_by -F issue_id=$(gh api repos/lavaskin/kura/issues/<blocker> --jq .id)` (`gh issue create` and `gh issue edit` can't set it, and `issue_id` is the blocker's REST id, not its number). The body can say why, but the relationship is the record.
- **Type:** one of `Bug` (something broken or not behaving as intended), `Feature` (new behaviour, or a change to what a feature does) or `Task` (everything else: tech debt, design cleanups, docs, CI, prototypes and research). A ticket that's several gets the type of most of its work.
- **Labels:** `tech debt` for cleanups that don't change what anything does, `documentation`, and `accessibility`. No labels that repeat the type, and none for priority, which is the board's Priority field.
- **Tech debt:** small items are bundled by priority into one ticket ("Tech debt: quick wins", "medium cleanups", "low priority cleanups"). Anything around 2 points or more gets its own.
- **The ticket is the spec,** and ends up as the spec as built. When the spec changes during development, rewrite its sections to match rather than appending a patch, and end it with a "How this changed during development" section: each change, why, and who decided it. The pull request gets a short "Changes from the ticket's first spec" section pointing there.
- **A small fix outside the ticket** can join the ticket being worked on rather than getting its own, when it blocks its pull request (a new advisory failing CI's audit) or is something small raised in its review. Add it to the ticket's body as an `## Extra: …` section, commit it separately on the same branch, and mention it in the pull request.
- **Deploying section:** note whether there is a database migration, a settings change, or anything to run or check by hand on deployment.

### Milestones

Each phase of the plan has a milestone, named `Kura <n>: <what>` so they sort in order, each with a short summary of the phase as its description.

- **A ticket that's part of a phase gets its milestone** when it's created. A follow-up feature to a phase's work joins that phase.
- **Anything else gets none:** tech debt, CI and docs that aren't a phase's planned work, even when a phase's work raised them, and bugs and ideas outside the plan. No milestone means side work, and the `tech debt` label still separates cleanups within it.
- **A milestone's progress bar counts closed tickets,** and tickets stay open until released, so it shows only released work. A phase's real state is on the board's Milestones view.

### Picking up work

- **"The next ticket"** is the first card in Todo in the board's order, even if one behind it has a higher priority. "The most important" means by priority; "the quickest" means the smallest size at the highest priority. All three come from Todo, never Backlog.
- **When Todo has nothing that can be picked up** (it's empty, or everything in it is blocked), "the next ticket" is the first unblocked card in the Backlog view's order instead.
- **Blocked tickets are skipped** by all three while a blocker is unfinished. A blocker is finished once it's merged (Awaiting Deploy or Done), since branches come off `dev`. List a ticket's blockers with `gh api repos/lavaskin/kura/issues/<n>/dependencies/blocked_by --jq '.[].number'`.
- **Picking up a blocked ticket by number:** say what blocks it and where that is on the board, and ask before starting.
- **Picking up a Backlog ticket by number** needs no asking: it moves straight to In Progress.

## The board

The board's Status is where a ticket's state lives, not whether the issue is open: tickets stay open until their work is released.

| Status | When |
|---|---|
| Backlog | Planned, but not in the current batch of work |
| Todo | Not started |
| In Progress | Picked up: its branch is made |
| In Testing | Its pull request is up and ready to test (CI may still be running) |
| Awaiting Deploy | Merged into `dev`, waiting for a release |
| Done | Released |

Whoever picks a ticket up moves it to In Progress and then In Testing. From In Testing on, the person testing and merging moves it, and closes it once released.

**Backlog keeps the board to the current batch of work.** While a phase is being worked on, every ticket outside it waits in Backlog, and goes back to Todo when its phase comes up. Backlog cards keep their Size and Priority. New tickets go in Todo; one specced as later work goes in Backlog. Tickets move into or out of Backlog only when the board's owner moves them or asks for it.

The board has three views: **Kanban**, every ticket by Status, **Milestones**, the same columns grouped by milestone, with side work under "No milestone", and **Backlog**, a table of the Backlog cards by Priority. Kanban and Milestones leave Backlog out (`-status:Backlog`, with its column hidden).

- **Size:** S (about 1 point: small focused change, up to ~300 lines), M (about 3: one endpoint and one screen, or a shared component rolled out across screens; ~600 to 1,400 lines), L (about 5: several endpoints and screens, a large conversion, or a prototype-then-build design ticket; ~1,500 to 4,000 lines). Size by scope, not lines alone: specs and tests are often half the diff. Bigger than an L gets split at a natural seam. A placeholder ("to be specced") gets a guessed size, revisited when it's specced.
- **Priority:** Medium is the default. High is for what's wanted soon (blockers and foundational work). Low is for cleanups and work that waits on other work. Cards in Awaiting Deploy or Done have none.
- **The board's "Pull request linked to issue" and "Pull request merged" workflows are off,** and stay off: the first moves a ticket back to In Progress whenever a pull request is linked to it, whatever its status.

Setting a field: `gh project item-edit --project-id PVT_kwHOAfTd1s4BwRMz --id <item id> --field-id <field id> --single-select-option-id <option id>`. An item's id: `gh project item-list 5 --owner lavaskin --format json --limit 300 | jq -r '.items[] | select(.content.number==<n> and .content.repository=="lavaskin/kura") | .id'` (the default limit is 30).

| Field | Field id | Options |
|---|---|---|
| Status | `PVTSSF_lAHOAfTd1s4BwRMzzhuOMfE` | Backlog `30ca48cc`, Todo `83a4d53a`, In Progress `b184b77d`, In Testing `63df75fc`, Awaiting Deploy `5a6c0076`, Done `7a6f156e` |
| Size | `PVTSSF_lAHOAfTd1s4BwRMzzhuOMgs` | S `644d77ae`, M `8b08f04a`, L `51b3cd35` |
| Priority | `PVTSSF_lAHOAfTd1s4BwRMzzhuOMgw` | High `4bdcd25a`, Medium `5224440c`, Low `1ae55d66` |

## Branches

- **`feature/<n>-<desc>`**, where `<n>` is the ticket's number and `<desc>` is 1 to 3 words in kebab-case: `feature/12-tag-implications`.
- **Off `dev`,** never `main`.
- **Made with `gh issue develop`,** so it's linked to the ticket and shows in its Development section: `gh issue develop <n> -R lavaskin/kura --name feature/<n>-<desc> --base dev --checkout`. Check with `gh issue develop --list <n> -R lavaskin/kura`.
- **A pull request stacked on another ticket's branch** (both changing the same files) targets that branch, and is retargeted to `dev` once it merges.

## Pull requests

- **Into `dev`.** The Link ticket workflow links each pull request to its ticket from the `feature/<n>-<desc>` branch name ([workflows](https://github.com/lavaskin/workflows#link-ticket)). A skipped branch passes the check too, so read the run's summary for "Linked to". Closing keywords (`Closes #n`) do nothing on pull requests into `dev`: GitHub only reads them in pull requests into the default branch.
- **The body** starts with an `Issue: <ticket URL>` line.
- **Only the person testing merges.**

## Changelog

`CHANGELOG.md` follows [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/), and each ticket's pull request adds its entries under `[Unreleased]`, in the same pull request.

- **What someone using kura would notice:** new screens, options and behaviour, and fixes. Changes no one can see add nothing, but dependency upgrades worth knowing go under Changed.
- **One short sentence each,** saying what changed, not how: the ticket and the pull request have the details.
- **Ending with the ticket:** `(#12)`.

## Versions and releases

The version is in `package.json` (`version`), bumped by hand following [semver](https://semver.org) when `dev` is merged into `main`, in batches. Ticket pull requests never change it.

To release, on `dev`, in one commit: bump the version, rename `[Unreleased]` to `[X.Y.Z] - YYYY-MM-DD` with a new empty `[Unreleased]` above it, and update the compare links at the bottom. Then open a pull request from `dev` into `main` titled `vX.Y.Z`, labelled `release`, with a `## Deploying` section, and merge it. The Release workflow tags it and makes the GitHub release from the changelog.

## Docs

- **Repo docs are written for someone new to the project:** they name no one (say the role), and say what the code does and why, not its history. History is in tickets, pull requests and the changelog.
- **The code has no comments.** A decision behind the code goes in the ADR for its topic (`docs/adr/`), and a hack gets a ticket. CI fails on a new comment.
