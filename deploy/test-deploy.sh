#!/usr/bin/env bash
set -euo pipefail

ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
WORK=$(mktemp -d)
ORIGIN="$WORK/origin"

cleanup() {
	local pidfile
	for pidfile in "$WORK/kura.pid" "$WORK/straggler.pid"; do
		if [[ -f "$pidfile" ]]; then
			kill "$(< "$pidfile")" 2> /dev/null || true
		fi
	done
	rm -rf "$WORK"
}
trap cleanup EXIT

export PATH="$WORK/bin:$PATH"
export XDG_CONFIG_HOME="$WORK/config"
export XDG_DATA_HOME="$WORK/share"
export KURA_DATA="$WORK/data"
export KURA_REPO="$ORIGIN"
export KURA_BRANCH=main
export KURA_PORT="${KURA_TEST_PORT:-4820}"
export KURA_START_TIMEOUT=2
export KURA_TEST_WORK="$WORK"
KURA_TEST_DATE=$(type -P date)
export KURA_TEST_DATE
unset KURA_PAUSE_COMMAND KURA_NETWORK

UNITS="$XDG_DATA_HOME/systemd/user"
DEPLOY="$KURA_DATA/current/deploy/deploy.sh"
passed=0

check() {
	local what="$1"
	shift
	if ! "$@"; then
		echo "FAIL: $what" >&2
		exit 1
	fi
	passed=$((passed + 1))
	echo "ok: $what"
}

equal() { [[ "$1" == "$2" ]] || { echo "  expected '$2', got '$1'" >&2; return 1; }; }
running() { curl -fsS --max-time 2 "http://127.0.0.1:${1:-$KURA_PORT}/api/status" 2> /dev/null | sed -E 's/.*"version":"([^"]*)".*/\1/'; }
deployed() { cat "$KURA_DATA/current/COMMIT"; }
head_of_origin() { git -C "$ORIGIN" rev-parse HEAD; }
release_count() { find "$KURA_DATA/releases" -mindepth 1 -maxdepth 1 -type d | wc -l; }
log_count() { find "$KURA_DATA/logs" -name 'deploy-*.log' | wc -l; }
newest_log() { find "$KURA_DATA/logs" -name 'deploy-*.log' | sort | tail -n 1; }
held() { cat "$KURA_DATA/held" 2> /dev/null || true; }
fails() { ! "$@" > /dev/null 2>&1; }

fails_saying() {
	local output
	if output=$("${@:2}" 2>&1); then
		return 1
	fi
	[[ "$output" == *"$1"* ]] || { echo "  expected it to say '$1', got: $output" >&2; return 1; }
}

commit() {
	local version="$1" build="${2:-exit 0}"
	echo "$version" > "$ORIGIN/version"
	echo "$build" > "$ORIGIN/build.sh"
	git -C "$ORIGIN" add -A
	git -C "$ORIGIN" commit --quiet -m "$version"
}

make_fakes() {
	mkdir -p "$WORK/bin" "$ORIGIN"
	cat > "$WORK/bin/systemctl" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail
echo "$*" >> "$KURA_TEST_WORK/systemctl.log"
pidfile="$KURA_TEST_WORK/kura.pid"

stop_kura() {
	if [[ -f "$pidfile" ]]; then
		pid=$(< "$pidfile")
		kill "$pid" 2> /dev/null || true
		while kill -0 "$pid" 2> /dev/null; do sleep 0.1; done
		rm "$pidfile"
	fi
}

case "$*" in
	"--user show-environment")
		echo "PATH=${KURA_TEST_SYSTEMD_PATH:-$PATH}"
		;;
	"--user stop kura.service")
		stop_kura
		;;
	"--user restart kura.service")
		stop_kura
		unit="$KURA_TEST_WORK/share/systemd/user/kura.service"
		directory=$(sed -n 's/^WorkingDirectory=//p' "$unit")
		read -r -a command <<< "$(sed -n 's/^ExecStart=//p' "$unit")"
		(cd "$directory" && exec "${command[@]}") > /dev/null 2>&1 &
		echo $! > "$pidfile"
		;;
esac
EOF
	chmod +x "$WORK/bin/systemctl"

	cat > "$WORK/bin/date" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail
now=$(($(cat "$KURA_TEST_WORK/clock" 2> /dev/null || echo 1767225600) + 1))
echo "$now" > "$KURA_TEST_WORK/clock"
exec "$KURA_TEST_DATE" --date="@$now" "$@"
EOF
	chmod +x "$WORK/bin/date"

	git init --quiet -b main "$ORIGIN"
	git -C "$ORIGIN" config user.email test@example.com
	git -C "$ORIGIN" config user.name test
	cp -r "$ROOT/deploy" "$ORIGIN/deploy"
	printf 'artifacts/\nnode_modules/\n' > "$ORIGIN/.gitignore"
	cat > "$ORIGIN/package.json" << 'EOF'
{
  "name": "fake-kura",
  "version": "1.0.0",
  "private": true,
  "scripts": {
    "build": "sh build.sh",
    "publish": "mkdir -p artifacts/kura && cp kura.py artifacts/kura/Kura && cp version artifacts/kura/version"
  }
}
EOF
	cat > "$ORIGIN/package-lock.json" << 'EOF'
{
  "name": "fake-kura",
  "version": "1.0.0",
  "lockfileVersion": 3,
  "requires": true,
  "packages": {
    "": {
      "name": "fake-kura",
      "version": "1.0.0"
    }
  }
}
EOF
	cat > "$ORIGIN/kura.py" << 'EOF'
#!/usr/bin/env python3
import http.server
import sys

port = int(sys.argv[sys.argv.index('--urls') + 1].rsplit(':', 1)[1])
version = open('version').read().strip()
if version in ('broken', 'starved'):
    sys.exit(1)


class Status(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        self.send_response(200 if self.path == '/api/status' else 404)
        self.send_header('Content-Type', 'application/json')
        self.end_headers()
        self.wfile.write(('{"version":"%s"}' % version).encode())

    def log_message(self, *args):
        pass


http.server.HTTPServer(('127.0.0.1', port), Status).serve_forever()
EOF
	chmod +x "$ORIGIN/kura.py"
}

make_fakes
check "install looks for its tools on the PATH systemd gives user services" \
	fails_saying "kura's deploys need git" env KURA_TEST_SYSTEMD_PATH="$WORK/nowhere" "$ROOT/deploy/deploy.sh" install

commit 0 'exit 1'
check "install fails when the first build does" fails "$ROOT/deploy/deploy.sh" install
check "install run again fails too while its commit is held (regression: it said kura was running)" fails "$ROOT/deploy/deploy.sh" install

commit broken
check "install fails when the first release doesn't start" fails "$ROOT/deploy/deploy.sh" install
check "a first release that doesn't start is deleted and held, and leaves nothing installed" \
	equal "$(release_count) $(held) $(readlink "$KURA_DATA/current" || true)" "0 $(head_of_origin) "
check "install run again fails too (regression: it said kura was running, since current still pointed at the release that didn't start)" \
	fails_saying "kura isn't installed yet" "$ROOT/deploy/deploy.sh" install

commit 1
"$ROOT/deploy/deploy.sh" install > /dev/null
check "install clones the branch, deploys it and starts kura" equal "$(running)" 1
check "install enables kura and the deploy timer" grep -q 'enable --now kura.service kura-deploy.timer' "$WORK/systemctl.log"
check "the units point at the data folder and the port" grep -qx "ExecStart=$KURA_DATA/current/Kura --urls http://127.0.0.1:$KURA_PORT" "$UNITS/kura.service"
check "the deploy service runs the running release's own deploy script" grep -qx "ExecStart=$KURA_DATA/current/deploy/deploy.sh deploy" "$UNITS/kura-deploy.service"

KURA_PORT=$((KURA_PORT + 1)) "$ROOT/deploy/deploy.sh" install > /dev/null
check "install run again applies a changed setting" equal "$(running "$((KURA_PORT + 1))")" 1
env -u KURA_PORT "$ROOT/deploy/deploy.sh" install > /dev/null
check "install run again without it keeps the setting it was installed with" equal "$(running "$((KURA_PORT + 1))")" 1
HOSTNAME=Kura-PC.example.com KURA_NETWORK=on "$ROOT/deploy/deploy.sh" install > "$WORK/installed"
check "install on the network says the address other devices open, by the machine's short name (regression: it kept the domain, which kura refuses)" \
	grep -qF "http://kura-pc.local:$KURA_PORT " "$WORK/installed"
"$ROOT/deploy/deploy.sh" install > /dev/null

logs=$(log_count)
"$DEPLOY" > /dev/null
check "with nothing new on the branch, a deploy does nothing" equal "$(release_count) $(log_count)" "1 $logs"

commit 2
"$DEPLOY" > /dev/null
check "a new commit is built and deployed" equal "$(running) $(deployed)" "2 $(head_of_origin)"

echo 'exit 1' > "$ORIGIN/deploy/deploy.sh"
commit 3 'exit 1'
check "a failed build fails the deploy (regression: a failed build step didn't stop the build)" fails "$DEPLOY"
check "a failed build leaves the running release alone" equal "$(running)" 2
check "a failed build holds its commit" equal "$(held)" "$(head_of_origin)"
logs=$(log_count)
"$DEPLOY" > /dev/null
check "a held commit isn't built again" equal "$(log_count)" "$logs"

cp "$ROOT/deploy/deploy.sh" "$ORIGIN/deploy/deploy.sh"
commit 4
"$DEPLOY" > /dev/null
check "a commit after a held one deploys, though the held one broke its own deploy script" equal "$(running) $(held)" "4 "

sed -i 's/^Description=.*/Description=broken/' "$ORIGIN/deploy/units/kura.service"
commit broken
releases=$(release_count)
check "a release that doesn't start fails the deploy" fails "$DEPLOY"
check "a release that doesn't start is rolled back and deleted" equal "$(running) $(release_count)" "4 $releases"
check "a release that doesn't start holds its commit" equal "$(held)" "$(head_of_origin)"
check "going back to a release brings back its own units" fails grep -q '^Description=broken' "$UNITS/kura.service"
cp "$ROOT/deploy/units/kura.service" "$ORIGIN/deploy/units/kura.service"

commit 6
"$DEPLOY" > /dev/null
"$DEPLOY" rollback > /dev/null
check "rollback goes back to the release before (regression: it went back to a release that had failed to start)" equal "$(running)" 4
check "rollback holds the branch's commit" equal "$(held)" "$(head_of_origin)"
"$DEPLOY" > /dev/null
check "a deploy after a rollback doesn't bring the commit back" equal "$(running)" 4
"$DEPLOY" rollback > /dev/null
"$DEPLOY" > /dev/null
check "rolling back twice doesn't bring the branch's commit back either (regression: the second rollback held the commit of the release it left, so the branch's deployed again)" equal "$(running) $(held)" "2 $(head_of_origin)"

echo 'KURA_PAUSE_COMMAND=true' > "$WORK/pause.env"
mkdir -p "$XDG_CONFIG_HOME/kura"
cp "$WORK/pause.env" "$XDG_CONFIG_HOME/kura/deploy.env"
commit 7
"$DEPLOY" > /dev/null
check "while the pause command says so, nothing deploys" equal "$(running)" 2
rm "$XDG_CONFIG_HOME/kura/deploy.env"
"$DEPLOY" > /dev/null
check "once it doesn't, the commit deploys" equal "$(running)" 7

"$DEPLOY" rollback > /dev/null
check "rollback skips releases it has gone back from before" equal "$(running)" 2
commit 7b 'exit 1'
"$DEPLOY" > /dev/null 2>&1 || true
logs=$(log_count)
"$DEPLOY" rollback > /dev/null
"$DEPLOY" > /dev/null
check "rolling back while the branch's commit is held keeps it held (regression: it held the commit of the release it left, so the one that failed was built again)" equal "$(running) $(held) $(log_count)" "1 $(head_of_origin) $logs"

commit 8
read -r -a unit_command <<< "$(sed -n 's/^ExecStart=//p' "$UNITS/kura-deploy.service")"
env -i HOME="$HOME" PATH="$PATH" XDG_CONFIG_HOME="$XDG_CONFIG_HOME" XDG_DATA_HOME="$XDG_DATA_HOME" KURA_TEST_WORK="$WORK" KURA_TEST_DATE="$KURA_TEST_DATE" \
	"${unit_command[@]}" > /dev/null
check "the deploy service deploys with none of the installer's settings in its environment" equal "$(running)" 8

logs=$(log_count)
echo "KURA_PORT=$((KURA_PORT + 1))" > "$XDG_CONFIG_HOME/kura/deploy.env"
"$DEPLOY" > /dev/null
check "a changed setting takes effect at the next check, which writes a log" equal "$(running "$((KURA_PORT + 1))") $(log_count)" "8 $((logs + 1))"
rm "$XDG_CONFIG_HOME/kura/deploy.env"
"$DEPLOY" > /dev/null
check "and so does changing it back" equal "$(running)" 8

check "kura's service gets no pause command when none is set" grep -qx 'Environment="Kura__PauseCommand="' "$UNITS/kura.service"
printf 'KURA_PAUSE_COMMAND=%q\n' 'pgrep -x "game" || test -e 100%\done' > "$XDG_CONFIG_HOME/kura/deploy.env"
logs=$(log_count)
"$DEPLOY" > /dev/null
check "a changed pause command restarts kura with it, quoted for systemd, so its indexing pauses too" \
	equal "$(grep '^Environment="Kura__PauseCommand=' "$UNITS/kura.service") $(log_count)" 'Environment="Kura__PauseCommand=pgrep -x \"game\" || test -e 100%%\\done" '"$((logs + 1))"
rm "$XDG_CONFIG_HOME/kura/deploy.env"
"$DEPLOY" > /dev/null

check "kura's service stays off the network unless it's turned on" grep -qx 'Environment=Kura__Network=false' "$UNITS/kura.service"
echo 'KURA_NETWORK=on' > "$XDG_CONFIG_HOME/kura/deploy.env"
logs=$(log_count)
"$DEPLOY" > /dev/null
check "turning the network on restarts kura with it" \
	equal "$(grep '^Environment=Kura__Network=' "$UNITS/kura.service") $(log_count)" "Environment=Kura__Network=true $((logs + 1))"
echo 'KURA_NETWORK=yes' > "$XDG_CONFIG_HOME/kura/deploy.env"
check "a network setting that isn't on or off is refused" fails_saying "KURA_NETWORK must be on or off" "$DEPLOY"
rm "$XDG_CONFIG_HOME/kura/deploy.env"
"$DEPLOY" > /dev/null

printf 'KURA_PAUSE_COMMAND=%q\n' "test -f $WORK/game" > "$XDG_CONFIG_HOME/kura/deploy.env"
commit 9 "touch $WORK/game"
"$DEPLOY" > /dev/null
check "a game starting during the build holds off the switch" equal "$(running)" 8
rm "$WORK/game"
"$DEPLOY" > /dev/null
check "once it ends, kura switches to the release already built" equal "$(running)" 9

printf 'KURA_PAUSE_COMMAND=%q\n' "grep -qx starved $KURA_DATA/current/version" > "$XDG_CONFIG_HOME/kura/deploy.env"
commit starved
"$DEPLOY" > /dev/null 2>&1 || true
check "a release that doesn't start while the pause command says to wait is rolled back, but not held" equal "$(running) $(held)" "9 "
rm "$XDG_CONFIG_HOME/kura/deploy.env"

commit 10 "sleep 30 > /dev/null 2>&1 & echo \$! > $WORK/straggler.pid"
"$DEPLOY" > /dev/null
commit 11
"$DEPLOY" > /dev/null 2>&1 || true
check "a process the build leaves running doesn't keep the next deploy out (regression: .NET's build servers held the deploy lock)" equal "$(running)" 11

"$DEPLOY" rollback > /dev/null
"$DEPLOY" rollback > /dev/null
check "rollback skips a release that never started (regression: it went back to one that didn't start while the pause command said to wait)" equal "$(running)" 9

for version in 12 13 14 15 16; do
	commit "$version"
	"$DEPLOY" > /dev/null
done
check "only the last 5 releases are kept" equal "$(release_count) $(running)" "5 16"

kept=("$KURA_DATA"/releases/*)
rm "${kept[-2]}/Kura"
check "a rollback to a release that doesn't start fails" fails "$DEPLOY" rollback
check "and goes back to the release it left, holding nothing (regression: it left kura down, with the branch's commit held)" equal "$(running) $(held)" "16 "

for n in $(seq -w 1 30); do
	touch "$KURA_DATA/logs/deploy-20000101-0000$n.log"
done
commit 17 'exit 1'
"$DEPLOY" > /dev/null 2>&1 || true
check "only the last 30 logs are kept, even when the deploy fails" equal "$(log_count)" 30
check "a failed deploy's log ends with why" grep -q '^The build failed' <(tail -n 1 "$(newest_log)")

"$DEPLOY" uninstall > /dev/null
check "uninstall removes the units" equal "$(find "$UNITS" -type f | wc -l)" 0

echo "All $passed checks passed."
