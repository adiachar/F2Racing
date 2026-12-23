#!/usr/bin/env bash
# setup.sh: one command on a fresh Ubuntu server (22.04 or 24.04, Intel/AMD or ARM) makes the F2Racing online server,
# and the same command again updates it (new module from the repo; the secrets and the database stay).
#
#   curl -fsSL https://raw.githubusercontent.com/adiachar/F2Racing/main/Server/deploy/setup.sh | sudo bash
#
# Options, put before "bash":  sudo BRANCH=main REGION=Mumbai DOMAIN=play.example.com GOOGLE_CLIENT_IDS=a,b TEAM_BLOCKED="x y,=z" bash
# Without a domain the server's own address is used through sslip.io (like 13-233-10-20.sslip.io), which gets a real
# HTTPS certificate. The secrets are made here, kept in /opt/f2server/.env (readable by root only) and never shown.
# Only the client key is printed (it is public by design: every copy of the game carries it), with the address.
set -euo pipefail

BRANCH="${BRANCH:-main}"
REGION="${REGION:-Mumbai}"
DIR=/opt/f2server
REPO=https://github.com/adiachar/F2Racing.git

[ "$(id -u)" = 0 ] || { echo "Run it with sudo."; exit 1; }
say() { printf '\n== %s\n' "$*"; }

say "Installing Docker and Git"
export DEBIAN_FRONTEND=noninteractive
apt-get update -q >/dev/null
apt-get install -y -q ca-certificates curl git openssl >/dev/null
command -v docker >/dev/null || curl -fsSL https://get.docker.com | sh >/dev/null

# a small server (1-2 GB) gets swap, for the module build and busy moments
if [ ! -f /swapfile ] && [ "$(free -m | awk '/Mem:/{print $2}')" -lt 3000 ]; then
  fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

mkdir -p "$DIR" && cd "$DIR"

say "Getting the server files (branch $BRANCH)"
rm -rf src
git clone -q --depth 1 --branch "$BRANCH" --filter=blob:none --sparse "$REPO" src
git -C src sparse-checkout set Server

say "Building the game's server module"
docker run --rm -v "$DIR/src/Server/nakama:/w" -w /w node:22 sh -c "npm ci --no-audit --no-fund --loglevel=error && npx tsc"
mkdir -p modules
cp src/Server/nakama/build/index.js modules/index.js
cp src/Server/deploy/docker-compose.yml src/Server/deploy/Caddyfile src/Server/deploy/nakama.yml .

if [ ! -f .env ]; then
  say "Making the secrets (kept on this server only)"
  ip=$(curl -fsS https://checkip.amazonaws.com || curl -fsS https://api.ipify.org)
  domain="${DOMAIN:-$(echo "$ip" | tr . -).sslip.io}"
  rnd() { openssl rand -hex "$1"; }
  (
    umask 077
    cat > .env <<EOT
DOMAIN=$domain
REGION=$REGION
DB_PASSWORD=$(rnd 24)
SERVER_KEY=f2-$(rnd 12)
SESSION_KEY=$(rnd 32)
REFRESH_KEY=$(rnd 32)
HTTP_KEY=$(rnd 24)
CONSOLE_PASSWORD=$(rnd 16)
CONSOLE_KEY=$(rnd 32)
GOOGLE_CLIENT_IDS=${GOOGLE_CLIENT_IDS:-}
TEAM_BLOCKED=${TEAM_BLOCKED:-}
EOT
  )
fi
# settings given on a later run replace the saved ones
setvar() { if [ -n "${2:-}" ]; then sed -i "s|^$1=.*|$1=$2|" .env; fi; }
setvar DOMAIN "${DOMAIN:-}"
setvar GOOGLE_CLIENT_IDS "${GOOGLE_CLIENT_IDS:-}"
# the real team names no player may use (team.ts): kept here only, never in the repo
grep -q '^TEAM_BLOCKED=' .env || echo 'TEAM_BLOCKED=' >> .env
setvar TEAM_BLOCKED "${TEAM_BLOCKED:-}"
chmod 600 .env

say "Starting the server"
docker compose up -d --remove-orphans >/dev/null
docker compose restart nakama >/dev/null       # loads a new module on an update

domain=$(grep '^DOMAIN=' .env | cut -d= -f2)
key=$(grep '^SERVER_KEY=' .env | cut -d= -f2)
say "Waiting for https://$domain (the certificate can take a minute)"
for _ in $(seq 1 60); do
  if curl -fsS "https://$domain/healthcheck" >/dev/null 2>&1; then
    cat <<EOT

The F2Racing server is up.

  Server address:  https://$domain
  Client key:      $key

Put both in the game's GitHub settings (Settings > Secrets and variables > Actions > Variables):
  MP_SERVER_URL = https://$domain
  MP_SERVER_KEY = $key
EOT
    exit 0
  fi
  sleep 5
done
echo "The server started, but https://$domain does not answer yet. Check that ports 80 and 443 are open to the internet"
echo "(on AWS: the instance's security group), then run this command again."
exit 1
