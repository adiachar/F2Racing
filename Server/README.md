# F2Racing online server

Multiplayer back end (plan: Docs/MULTIPLAYER.md). Nothing here is part of the Unity build.

- `nakama/`: the Nakama (v3.42.0) server module in TypeScript: sign-in (guest device ID or Google), 10-digit Player IDs, unique names with a live check, rooms (seats, ready, ghost, chat with a rude-word filter, kick, host hand-over, race start and results), live counts, rate limits, and locks on every Nakama call the game does not use.
  - `npm ci && npx tsc` builds `build/index.js` (the module Nakama loads).
  - `node test/rules.test.mjs`: name rules (shape, look-alikes, rude words, reserved names, ideas) and the chat filter.
  - `node test/rooms.mjs <base> <server key> [--long]`: robot players in rooms over the real-time socket.
  - `node test/smoke.mjs <base> <server key> <robots>`: robot players against a running server (sign-up, name race, rename rules, limits, locked calls, latency).
  - `test/local.yml`: config for a local test server only; its keys are throwaway test values. Production keys come from deploy secrets, never from this repo.
- `deploy/`: the real server. `setup.sh` on a fresh Ubuntu server (one command, see its header) installs Docker, builds the module from this repo, makes the secrets on the server (`/opt/f2server/.env`, root only), and starts Postgres, Nakama and Caddy (HTTPS with a free certificate; the address is the server's own IP through sslip.io unless DOMAIN is given). Running it again updates the module and keeps the secrets and the database. The admin console listens on 127.0.0.1:7351 only (SSH tunnel). Tested Dec 9 with Docker locally: rooms.mjs 61/61 through Caddy (HTTPS + WSS), a faked X-Forwarded-For is overwritten (the sign-in limit held at 60).
