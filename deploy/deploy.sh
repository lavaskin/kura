#!/usr/bin/env bash
set -euo pipefail

KEEP_RELEASES=5
KEEP_LOGS=30

main() {
	load_settings
	case "${1:-deploy}" in
		install) install ;;
		deploy | rollback) holding_lock "${1:-deploy}" ;;
		locked-deploy) deploy ;;
		locked-rollback) rollback ;;
		uninstall) uninstall ;;
		*)
			echo "Usage: deploy.sh [install | deploy | rollback | uninstall]" >&2
			return 2
			;;
	esac
}

load_settings() {
	local config="${XDG_CONFIG_HOME:-$HOME/.config}/kura/deploy.env"
	if [[ -f "$config" ]]; then
		set -a
		source "$config"
		set +a
	fi
	DATA="${KURA_DATA:-${XDG_DATA_HOME:-$HOME/.local/share}/kura}"
	REPO="${KURA_REPO:-https://github.com/lavaskin/kura.git}"
	BRANCH="${KURA_BRANCH:-main}"
	PORT="${KURA_PORT:-5080}"
	START_TIMEOUT="${KURA_START_TIMEOUT:-60}"
	PAUSE_COMMAND="${KURA_PAUSE_COMMAND:-}"
	UNITS="${KURA_UNITS:-${XDG_DATA_HOME:-$HOME/.local/share}/systemd/user}"
	read -r -a SYSTEMCTL <<< "${KURA_SYSTEMCTL:-systemctl --user}"
	SRC="$DATA/src"
	RELEASES="$DATA/releases"
	CURRENT="$DATA/current"
	LOGS="$DATA/logs"
	HELD="$DATA/held"
}

install() {
	local tool
	for tool in git node npm dotnet curl flock; do
		command -v "$tool" > /dev/null || fail "kura needs $tool to build its releases."
	done
	(( $(node -p 'process.versions.node.split(".")[0]') >= 24 )) || fail "kura needs Node 24 or later."
	dotnet --list-sdks | grep -qE '^(1[0-9]|[2-9][0-9])\.' || fail "kura needs the .NET 10 SDK or later."

	mkdir -p "$DATA"
	if [[ ! -d "$SRC/.git" ]]; then
		git clone --quiet --branch "$BRANCH" "$REPO" "$SRC"
	fi
	"$SRC/deploy/deploy.sh" deploy
	"${SYSTEMCTL[@]}" enable kura.service kura-deploy.timer
	"${SYSTEMCTL[@]}" start kura-deploy.timer
	echo "kura is running on http://127.0.0.1:$PORT, and deploys each new commit on $BRANCH within 5 minutes."
}

holding_lock() {
	mkdir -p "$DATA"
	local status=0
	flock --nonblock --close --conflict-exit-code 200 "$DATA/deploy.lock" "${BASH_SOURCE[0]}" "locked-$1" || status=$?
	((status != 200)) || echo "Another deploy is running." >&2
	return "$status"
}

deploy() {
	git -C "$SRC" fetch --quiet origin "+refs/heads/$BRANCH:refs/remotes/origin/$BRANCH"
	local target
	target=$(git -C "$SRC" rev-parse "origin/$BRANCH")

	[[ "$(commit_of "$CURRENT")" == "$target" ]] && return 0
	[[ -f "$HELD" && "$(< "$HELD")" == "$target" ]] && return 0
	if [[ -n "$PAUSE_COMMAND" ]] && sh -c "$PAUSE_COMMAND" > /dev/null 2>&1; then
		echo "Not deploying ${target:0:7} yet: the pause command says to wait."
		return 0
	fi

	start_log
	echo "Deploying ${target:0:7} from $BRANCH."
	git -C "$SRC" checkout --quiet --force --detach "$target"
	git -C "$SRC" clean --quiet --force -d

	local release previous
	release="$RELEASES/$(date +%Y%m%d-%H%M%S)-${target:0:7}"
	previous=$(release_of "$CURRENT")
	if ! build "$release"; then
		echo "$target" > "$HELD"
		fail "The build failed, so nothing changed. ${target:0:7} won't be tried again until $BRANCH moves on."
	fi
	echo "$target" > "$release/COMMIT"

	install_units
	switch_to "$release"
	if ! wait_until_up; then
		echo "$target" > "$HELD"
		if [[ -n "$previous" ]]; then
			switch_to "$previous"
			rm -rf "$release"
			wait_until_up || true
			fail "${target:0:7} didn't start, so kura is back on $(basename "$previous"). ${target:0:7} won't be tried again until $BRANCH moves on."
		fi
		fail "${target:0:7} didn't start, and there's no earlier release to go back to."
	fi

	rm -f "$HELD"
	prune
	echo "kura is running $(basename "$release")."
}

rollback() {
	local current previous
	current=$(release_of "$CURRENT")
	[[ -n "$current" ]] || fail "kura isn't deployed yet."
	previous=$(releases | awk -v current="$current" '$0 == current { print before; exit } { before = $0 }')
	[[ -n "$previous" ]] || fail "There's no release older than $(basename "$current") to go back to."

	commit_of "$current" > "$HELD"
	switch_to "$previous"
	wait_until_up || fail "$(basename "$previous") didn't start either. Check: journalctl --user -u kura"
	echo "kura is back on $(basename "$previous"). $(basename "$current") won't be deployed again until $BRANCH moves on (or delete $HELD)."
}

uninstall() {
	"${SYSTEMCTL[@]}" disable --now kura-deploy.timer kura.service || true
	rm -f "$UNITS/kura.service" "$UNITS/kura-deploy.service" "$UNITS/kura-deploy.timer"
	"${SYSTEMCTL[@]}" daemon-reload
	echo "kura's services are gone. Its releases, logs and clone are still in $DATA; delete it to remove them. Libraries keep their .kura folders."
}

build() {
	(
		cd "$SRC" &&
			rm -rf artifacts/kura &&
			npm ci --no-fund --no-audit &&
			npm run build &&
			npm run publish
	) && mkdir -p "$RELEASES" && mv "$SRC/artifacts/kura" "$1"
}

install_units() {
	mkdir -p "$UNITS"
	local template
	for template in "$SRC"/deploy/units/*; do
		sed -e "s#@DATA@#$DATA#g" -e "s#@BRANCH@#$BRANCH#g" -e "s#@PORT@#$PORT#g" -e "s#@UNITS@#$UNITS#g" \
			"$template" > "$UNITS/$(basename "$template")"
	done
	"${SYSTEMCTL[@]}" daemon-reload
}

switch_to() {
	ln -sfn "$1" "$CURRENT.next"
	mv -Tf "$CURRENT.next" "$CURRENT"
	"${SYSTEMCTL[@]}" restart kura.service
}

wait_until_up() {
	local deadline=$((SECONDS + START_TIMEOUT))
	while ((SECONDS < deadline)); do
		curl -fsS --max-time 2 -o /dev/null "http://127.0.0.1:$PORT/api/status" 2> /dev/null && return 0
		sleep 1
	done
	return 1
}

prune() {
	local current release log
	current=$(release_of "$CURRENT")
	releases | sort -r | tail -n "+$((KEEP_RELEASES + 1))" | while read -r release; do
		[[ "$release" == "$current" ]] || rm -rf "$release"
	done
	find "$LOGS" -maxdepth 1 -name 'deploy-*.log' | sort -r | tail -n "+$((KEEP_LOGS + 1))" | while read -r log; do
		rm -f "$log"
	done
}

releases() {
	[[ -d "$RELEASES" ]] && find "$RELEASES" -mindepth 1 -maxdepth 1 -type d | sort
	return 0
}

release_of() {
	[[ -L "$1" ]] && readlink "$1"
	return 0
}

commit_of() {
	[[ -f "$1/COMMIT" ]] && cat "$1/COMMIT"
	return 0
}

start_log() {
	mkdir -p "$LOGS"
	exec > >(tee -a "$LOGS/deploy-$(date +%Y%m%d-%H%M%S).log") 2>&1
}

fail() {
	echo "$1" >&2
	exit 1
}

main "$@"; exit
