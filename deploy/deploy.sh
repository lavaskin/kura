#!/usr/bin/env bash
set -euo pipefail

KEEP_RELEASES=5
KEEP_LOGS=30
LOG_WRITER=""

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
	local installed_data config="${XDG_CONFIG_HOME:-$HOME/.config}/kura/deploy.env"
	installed_data=$(CDPATH='' cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
	[[ -f "$installed_data/install.env" ]] || installed_data=""
	if [[ -f "$config" ]]; then
		set -a
		source "$config"
		set +a
	fi
	DATA="${installed_data:-${KURA_DATA:-${XDG_DATA_HOME:-$HOME/.local/share}/kura}}"
	[[ "$DATA" =~ ^/[A-Za-z0-9._/-]+$ ]] || fail "The data folder must be a full path of letters, digits and . _ - /, since kura's systemd units name it: $DATA"
	if [[ -f "$DATA/install.env" ]]; then
		source "$DATA/install.env"
	fi
	REPO="${KURA_REPO:-https://github.com/lavaskin/kura.git}"
	BRANCH="${KURA_BRANCH:-${installed_branch:-main}}"
	PORT="${KURA_PORT:-${installed_port:-5080}}"
	START_TIMEOUT="${KURA_START_TIMEOUT:-60}"
	PAUSE_COMMAND="${KURA_PAUSE_COMMAND:-}"
	NETWORK="${KURA_NETWORK:-off}"
	UNITS="${XDG_DATA_HOME:-$HOME/.local/share}/systemd/user"
	SRC="$DATA/src"
	RELEASES="$DATA/releases"
	CURRENT="$DATA/current"
	LOGS="$DATA/logs"
	HELD="$DATA/held"

	[[ "$PORT" =~ ^[0-9]+$ ]] || fail "KURA_PORT must be a port number: $PORT"
	[[ "$START_TIMEOUT" =~ ^[0-9]+$ ]] || fail "KURA_START_TIMEOUT must be a number of seconds: $START_TIMEOUT"
	[[ "$NETWORK" == on || "$NETWORK" == off ]] || fail "KURA_NETWORK must be on or off: $NETWORK"
}

install() {
	local path tool script
	path=$(systemctl --user show-environment | sed -n 's/^PATH=//p')
	[[ -n "$path" ]] || fail "systemd gives user services no PATH, so kura's deploys couldn't find their tools."
	PATH=$path
	for tool in git node npm dotnet curl flock chrt ionice; do
		command -v "$tool" > /dev/null || fail "kura's deploys need $tool, on the PATH systemd gives user services: $PATH"
	done
	(( $(node -p 'process.versions.node.split(".")[0]') >= 24 )) || fail "kura needs Node 24 or later."
	grep -qE '^(1[0-9]|[2-9][0-9])\.' <<< "$(dotnet --list-sdks)" || fail "kura needs the .NET 10 SDK or later."

	mkdir -p "$DATA"
	if [[ ! -d "$SRC/.git" ]]; then
		git clone --quiet --branch "$BRANCH" "$REPO" "$SRC"
	fi
	printf 'installed_branch=%q\ninstalled_port=%q\n' "$BRANCH" "$PORT" > "$DATA/install.env"
	script="$SRC/deploy/deploy.sh"
	[[ ! -x "$CURRENT/deploy/deploy.sh" ]] || script="$CURRENT/deploy/deploy.sh"
	chrt --idle 0 ionice -c 3 "$script" deploy
	[[ -L "$CURRENT" ]] || fail "kura isn't installed yet: run install again once the reason above is gone."
	systemctl --user enable --now kura.service kura-deploy.timer
	wait_until_up || fail "kura isn't answering on http://127.0.0.1:$PORT. Check: journalctl --user -u kura"
	echo "kura is running on http://127.0.0.1:$PORT, and checks $BRANCH for a new commit every 5 minutes."
	[[ "$NETWORK" == off ]] || echo "Other devices on the network can open it at http://$(hostname | tr '[:upper:]' '[:lower:]').local:$PORT once a password is set."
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
	local target running
	target=$(git -C "$SRC" rev-parse "origin/$BRANCH")
	running=$(release_of "$CURRENT")

	if [[ -n "$running" ]] && ! units_match "$running"; then
		start_log
		echo "kura's settings changed, so it's restarting with them."
		switch_to "$running"
		wait_until_up || fail "kura didn't start with the new settings. Check: journalctl --user -u kura"
	fi
	if [[ "$(commit_of "$running")" == "$target" ]]; then
		echo "Nothing to deploy: kura is running ${target:0:7}, the newest commit on $BRANCH."
		return 0
	fi
	if [[ -f "$HELD" && "$(< "$HELD")" == "$target" ]]; then
		echo "Not deploying ${target:0:7}: it's held, since it failed to build or start, or kura was rolled back from it. Deleting $HELD lets it deploy."
		return 0
	fi
	if paused; then
		echo "Not deploying ${target:0:7} yet: the pause command says to wait."
		return 0
	fi

	start_log
	local release
	release=$(built_release "$target")
	if [[ -n "$release" ]]; then
		echo "Deploying ${target:0:7} from $BRANCH, already built as $(basename "$release")."
	else
		echo "Deploying ${target:0:7} from $BRANCH."
		git -C "$SRC" checkout --quiet --force --detach "$target"
		git -C "$SRC" clean --quiet --force -d
		release="$RELEASES/$(date -u +%Y%m%d-%H%M%S)-${target:0:7}"
		if ! build "$release" "$target"; then
			hold "$target" "The build failed, so nothing changed."
			exit 1
		fi
		if paused; then
			echo "Built $(basename "$release"), but the pause command now says to wait, so kura switches to it at a check once it doesn't."
			return 0
		fi
	fi

	switch_to "$release"
	if wait_until_up; then
		touch "$release/STARTED"
		rm -f "$HELD"
		prune_releases
		echo "kura is running $(basename "$release")."
		return 0
	fi
	local back=", and there's no earlier release to go back to"
	[[ -z "$running" ]] || back=", so kura is back on $(basename "$running")"
	if paused; then
		go_back_to "$running"
		echo "${target:0:7} didn't start while the pause command said to wait$back. It's tried again once the command doesn't say to wait."
		exit 1
	fi
	go_back_to "$running"
	rm -rf "$release"
	hold "$target" "${target:0:7} didn't start$back."
	exit 1
}

rollback() {
	local running previous branch_commit
	running=$(release_of "$CURRENT")
	[[ -n "$running" ]] || fail "kura isn't deployed yet."
	previous=$(release_before "$running")
	[[ -n "$previous" ]] || fail "There's no release before $(basename "$running") to go back to: rollback skips any that never started, and any it has gone back from before."
	branch_commit=$(git -C "$SRC" rev-parse "origin/$BRANCH")

	switch_to "$previous"
	if ! wait_until_up; then
		go_back_to "$running"
		fail "$(basename "$previous") didn't start, so kura is back on $(basename "$running"). Check: journalctl --user -u kura"
	fi
	touch "$running/ROLLED_BACK"
	hold "$branch_commit" "kura is back on $(basename "$previous")."
}

uninstall() {
	systemctl --user stop kura-deploy.timer kura-deploy.service || true
	systemctl --user disable --now kura-deploy.timer kura.service || true
	rm -f "$UNITS/kura.service" "$UNITS/kura-deploy.service" "$UNITS/kura-deploy.timer"
	systemctl --user daemon-reload
	echo "kura's services are gone. Its releases, logs and clone are still in $DATA; delete it to remove them. Libraries keep their .kura folders."
}

build() {
	(
		cd "$SRC" &&
			rm -rf artifacts/kura &&
			npm ci --no-fund --no-audit &&
			npm run build &&
			npm run publish &&
			mkdir artifacts/kura/deploy &&
			cp -r deploy/deploy.sh deploy/units artifacts/kura/deploy/ &&
			echo "$2" > artifacts/kura/COMMIT
	) && mkdir -p "$RELEASES" && mv "$SRC/artifacts/kura" "$1"
}

switch_to() {
	install_units "$1"
	rm -f "$1/ROLLED_BACK"
	ln -sfn "$1" "$CURRENT.next"
	mv -Tf "$CURRENT.next" "$CURRENT"
	systemctl --user restart kura.service
}

go_back_to() {
	if [[ -n "$1" ]]; then
		switch_to "$1"
		wait_until_up || true
	else
		systemctl --user stop kura.service
		rm -f "$CURRENT"
	fi
}

install_units() {
	local template
	mkdir -p "$UNITS"
	for template in "$1"/deploy/units/*; do
		render_unit "$template" > "$UNITS/$(basename "$template")"
	done
	systemctl --user daemon-reload
}

units_match() {
	local template
	for template in "$1"/deploy/units/*; do
		cmp -s <(render_unit "$template") "$UNITS/$(basename "$template")" || return 1
	done
}

render_unit() {
	local line pause=${PAUSE_COMMAND//\\/\\\\}
	pause=${pause//\"/\\\"}
	pause=${pause//%/%%}
	while IFS= read -r line || [[ -n "$line" ]]; do
		line=${line//@DATA@/"$DATA"}
		line=${line//@PORT@/"$PORT"}
		line=${line//@PAUSE_COMMAND@/"$pause"}
		line=${line//@NETWORK@/"$([[ "$NETWORK" == on ]] && echo true || echo false)"}
		printf '%s\n' "$line"
	done < "$1"
}

wait_until_up() {
	local deadline=$((SECONDS + START_TIMEOUT))
	while ((SECONDS < deadline)); do
		curl -fsS --max-time 2 -o /dev/null "http://127.0.0.1:$PORT/api/status" 2> /dev/null && return 0
		sleep 0.2
	done
	return 1
}

prune_releases() {
	local current release
	current=$(release_of "$CURRENT")
	releases | sort -r | tail -n "+$((KEEP_RELEASES + 1))" | while read -r release; do
		[[ "$release" == "$current" ]] || rm -rf "$release"
	done
}

paused() {
	[[ -n "$PAUSE_COMMAND" ]] && sh -c "$PAUSE_COMMAND" > /dev/null 2>&1
}

hold() {
	echo "$1" > "$HELD"
	echo "$2 ${1:0:7} won't be deployed until $BRANCH moves on to another commit, or $HELD is deleted."
}

releases() {
	[[ -d "$RELEASES" ]] && find "$RELEASES" -mindepth 1 -maxdepth 1 -type d | sort
	return 0
}

built_release() {
	local release
	while read -r release; do
		if [[ "$(commit_of "$release")" == "$1" ]]; then
			echo "$release"
		fi
	done < <(releases) | tail -n 1
}

release_before() {
	local release before=""
	while read -r release; do
		[[ "$release" != "$1" ]] || break
		if [[ -f "$release/STARTED" && ! -f "$release/ROLLED_BACK" ]]; then
			before=$release
		fi
	done < <(releases)
	echo "$before"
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
	[[ -z "$LOG_WRITER" ]] || return 0
	local log
	mkdir -p "$LOGS"
	find "$LOGS" -maxdepth 1 -name 'deploy-*.log' | sort -r | tail -n "+$KEEP_LOGS" | while read -r log; do
		rm -f "$log"
	done
	exec 3>&1 4>&2 > >(tee -a "$LOGS/deploy-$(date -u +%Y%m%d-%H%M%S).log") 2>&1
	LOG_WRITER=$!
	trap finish_log EXIT
}

finish_log() {
	local tries=50
	exec 1>&3 2>&4
	while kill -0 "$LOG_WRITER" 2> /dev/null && ((tries-- > 0)); do
		sleep 0.1
	done
}

fail() {
	echo "$1" >&2
	exit 1
}

main "$@"; exit
