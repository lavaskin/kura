# Changelog

All notable changes to kura are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Add a folder as a library, and kura indexes every image, animation and video in it, keeping its database and thumbnails inside the folder in `.kura/` (#3).
- kura watches each library while it runs and catches up on what changed while it wasn't, keeping a moved or renamed file's image and listing the files it can't read (#3).
- A library's page shows its images newest first, and the top bar switches between libraries and shows indexing progress (#3).
- Indexing runs at low priority and waits while `KURA_PAUSE_COMMAND` says to, like deploys (#3).

### Changed

- kura's mark is now the kanji 蔵, shown in the top bar and the browser tab, and its colour is a pastel red instead of pink (#23).

## [0.1.0] - 2026-12-17

### Added

- kura's first page, served with its API by one app on `127.0.0.1`, showing the version in the top bar (#1).
- `deploy/deploy.sh install` installs kura as a user service that deploys each new commit on `main` by itself, with `rollback` to go back a release (#2).

[Unreleased]: https://github.com/lavaskin/kura/compare/v0.1.0...dev
[0.1.0]: https://github.com/lavaskin/kura/releases/tag/v0.1.0
