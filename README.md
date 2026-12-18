# kura

A local booru: point it at a folder of images and tag, search and sort them in bulk from the browser. The images stay where they are, and the tags live in a SQLite database inside the folder, in `.kura/`.

Work is tracked on the [Kura board](https://github.com/users/lavaskin/projects/5). How tickets, branches and releases work: [CONTRIBUTING.md](CONTRIBUTING.md).

## Running it locally

You need Node 24 or later, the .NET 10 SDK, and ffmpeg (kura reads videos with it, and the tests make them).

```sh
npm install
npm run api      # the API on http://127.0.0.1:5081
npm start        # the site on http://localhost:4202, forwarding /api to the API
```

## Building

```sh
npm run build    # the site, into dist/kura/browser
npm run publish  # the app, with the site inside, into artifacts/kura (self-contained for linux-x64)
cd artifacts/kura && ./Kura   # serves both on http://127.0.0.1:5080
```

The published app runs from its own folder, since it finds the site in `wwwroot/` beside it.

## Installing it

`deploy/deploy.sh install` installs kura as a systemd user service on `http://127.0.0.1:5080`, which deploys each new commit on `main` by itself: [docs/setup.md](docs/setup.md#installing-it).

## Docs

- [docs/architecture.md](docs/architecture.md): how the site and the API fit together
- [docs/design.md](docs/design.md): how kura looks and what it says
- [docs/testing.md](docs/testing.md): what gets tested, and how
- [docs/setup.md](docs/setup.md): settings and ports
- [docs/adr/](docs/adr/README.md): why things are the way they are
