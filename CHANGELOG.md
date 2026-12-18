# Changelog

All notable changes to kura are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- kura's first page, served with its API by one app on `127.0.0.1`, showing the version in the top bar (#1).
- `deploy/deploy.sh install` installs kura as a user service that deploys each new commit on `main` by itself, with `rollback` to go back a release (#2).

[Unreleased]: https://github.com/lavaskin/kura/commits/dev
