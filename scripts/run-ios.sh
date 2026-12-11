#!/bin/zsh
set -euo pipefail

SCRIPT_DIR="${0:A:h}"
REPO_ROOT="${SCRIPT_DIR:h}"
cd "$REPO_ROOT"

# Cursor can export a DEVELOPER_DIR for an Xcode that no longer exists.
if [[ -d /Applications/Xcode.app/Contents/Developer ]]; then
	export DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer
fi
[[ -x "$HOME/.dotnet/dotnet" ]] && export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"

APP_ID="com.logicloop18.valuefinder"
PROJECT_FILE="ValueFinder.csproj"
CONFIGURATION="${CONFIGURATION:-Debug}"

DO_BUILD=false
TARGET=""
SIMULATOR_NAME="${SIMULATOR_NAME:-}"
DEVICE_ID="${DEVICE_ID:-}"
CONSOLE=false

usage() {
	cat <<'EOF'
Usage: ./scripts/run-ios.sh --sim|--device [options]

  --sim            Install + launch on an iOS 27 iPhone simulator
  --device         Install + launch on a paired iPhone (USB or Wi-Fi)
  --build          Build before install (omit to reuse the last app bundle)
  --name <sim>     Simulator name or UDID (default: booted, then iPhone 18 Pro)
  --udid <udid>    Physical device UDID (default: first available paired)
  --console        Stream the app console until Ctrl-C
EOF
}

while [[ $# -gt 0 ]]; do
	case "$1" in
		--sim) TARGET=sim; shift ;;
		--device) TARGET=device; shift ;;
		--build) DO_BUILD=true; shift ;;
		--name) SIMULATOR_NAME="${2:?--name needs a value}"; shift 2 ;;
		--udid) DEVICE_ID="${2:?--udid needs a value}"; shift 2 ;;
		--console) CONSOLE=true; shift ;;
		-h|--help) usage; exit 0 ;;
		*) echo "error: unknown option '$1'"; usage; exit 1 ;;
	esac
done

[[ -n "$TARGET" ]] || { echo "error: pass --sim or --device"; usage; exit 1; }

build() {
	local rid="$1"
	echo "Building $CONFIGURATION for $rid..."
	dotnet build "$PROJECT_FILE" -c "$CONFIGURATION" -f net11.0-ios -p:RuntimeIdentifier="$rid"
}

require_app_bundle() {
	[[ -d "$1" ]] || { echo "error: app bundle missing: $1 (run again with --build)"; exit 1; }
}

# --- Simulator -------------------------------------------------------------

pick_simulator() {
	SIMULATOR_JSON="$(xcrun simctl list devices available -j)" REQUESTED="$1" python3 <<'PY' || true
import json, os, re, sys

requested = os.environ.get("REQUESTED", "").strip()
devices = []
for runtime, items in json.loads(os.environ["SIMULATOR_JSON"]).get("devices", {}).items():
	m = re.search(r"iOS-(\d+)(?:-(\d+))?", runtime)
	version = (int(m.group(1)), int(m.group(2) or 0)) if m else (0, 0)
	for d in items:
		if d.get("isAvailable") and d.get("name", "").startswith("iPhone") and version[0] == 27:
			devices.append({**d, "version": version, "booted": d.get("state") == "Booted"})

def best(matches):
	return max(matches, key=lambda d: (d["booted"], d["version"])) if matches else None

if requested:
	selected = best([d for d in devices if requested.lower() in (d["udid"].lower(), d["name"].lower())])
else:
	selected = best([d for d in devices if d["booted"]]) or best([d for d in devices if d["name"] == "iPhone 18 Pro"]) or best(devices)

if not selected:
	sys.exit(1)
print(f"{selected['udid']}\t{selected['name']}")
PY
}

show_simulator() {
	local udid="$1" developer_dir="${DEVELOPER_DIR:-$(xcode-select -p)}" app
	# Xcode 27 replaced Simulator.app with Device Hub.
	for app in \
		"$developer_dir/Applications/Simulator.app" \
		"${developer_dir%/Contents/Developer}/Applications/Simulator.app" \
		"${developer_dir%/Developer}/Applications/DeviceHub.app"; do
		if [[ -d "$app" ]]; then
			open "$app" --args -CurrentDeviceUDID "$udid"
			return
		fi
	done
	echo "Warning: no Simulator or Device Hub app found. The simulator is booted without a window."
}

run_sim() {
	local rid=iossimulator-arm64
	local app_bundle="bin/$CONFIGURATION/net11.0-ios/$rid/ValueFinder.app"
	local selection udid name

	selection="$(pick_simulator "$SIMULATOR_NAME")"
	if [[ -z "$selection" ]]; then
		echo "No iOS 27 iPhone simulator matched '${SIMULATOR_NAME:-any}'."
		xcrun simctl list devices available
		exit 1
	fi
	udid="${selection%%$'\t'*}"
	name="${selection#*$'\t'}"

	[[ "$DO_BUILD" == true ]] && build "$rid"
	require_app_bundle "$app_bundle"

	xcrun simctl boot "$udid" >/dev/null 2>&1 || true
	show_simulator "$udid"
	echo "Using simulator: $name ($udid)"

	xcrun simctl install "$udid" "$app_bundle"
	if [[ "$CONSOLE" == true ]]; then
		xcrun simctl launch --console-pty --terminate-running-process "$udid" "$APP_ID"
	else
		xcrun simctl launch --terminate-running-process "$udid" "$APP_ID"
		echo "Done."
	fi
}

# --- Device ----------------------------------------------------------------

pick_device() {
	local json_file
	json_file="$(mktemp -t devicectl)"
	xcrun devicectl list devices --json-output "$json_file" >/dev/null 2>&1 || true
	JSON_FILE="$json_file" python3 <<'PY' || true
import json, os

try:
	devices = json.load(open(os.environ["JSON_FILE"]))["result"]["devices"]
except Exception:
	devices = []

phones = [
	d for d in devices
	if d.get("hardwareProperties", {}).get("reality") == "physical"
	and d.get("hardwareProperties", {}).get("platform") == "iOS"
]
connected = [d for d in phones if d.get("connectionProperties", {}).get("tunnelState") == "connected"]
chosen = (connected or phones or [None])[0]
if chosen:
	print(chosen["hardwareProperties"]["udid"])
PY
	rm -f "$json_file"
}

find_mlaunch() {
	local matches=("${DOTNET_ROOT:-$HOME/.dotnet}"/packs/Microsoft.iOS.Sdk.net11.0_*/*/tools/bin/mlaunch(N))
	(( ${#matches} )) && print -r -- "${matches[-1]}"
}

# Wi-Fi tunnels drop when the phone sleeps; asking for device details reopens one.
connect_device() {
	local attempt
	for attempt in 1 2 3; do
		if xcrun devicectl device info details --device "$DEVICE_ID" >/dev/null 2>&1; then
			return 0
		fi
		echo "Waiting for the iPhone connection (attempt $attempt of 3). Keep it unlocked and on the same Wi-Fi..."
		sleep 3
	done
	return 1
}

install_on_device() {
	local app_bundle="$1" mlaunch attempt
	for attempt in 1 2; do
		xcrun devicectl device install app --device "$DEVICE_ID" "$app_bundle" && return 0
		echo "devicectl install failed (attempt $attempt of 2); reconnecting..."
		connect_device || true
	done
	mlaunch="$(find_mlaunch)"
	if [[ -n "$mlaunch" ]]; then
		echo "Retrying install with mlaunch..."
		"$mlaunch" --installdev "$app_bundle/" --devname "$DEVICE_ID" && return 0
	fi
	return 1
}

run_device() {
	local rid=ios-arm64
	local app_bundle="bin/$CONFIGURATION/net11.0-ios/$rid/ValueFinder.app"
	local output

	[[ -n "$DEVICE_ID" ]] || DEVICE_ID="$(pick_device)"
	if [[ -z "$DEVICE_ID" ]]; then
		echo "No paired iPhone found."
		echo "USB: plug in, unlock, and trust this Mac."
		echo "Wi-Fi: pair once in Xcode's Device Hub with 'Connect via network'."
		xcrun devicectl list devices 2>/dev/null | head -20 || true
		exit 1
	fi
	echo "Target device: $DEVICE_ID"

	[[ "$DO_BUILD" == true ]] && build "$rid"
	require_app_bundle "$app_bundle"

	if ! connect_device; then
		echo "Could not reach the iPhone over the network."
		echo "Unlock it and keep the screen on, make sure it is on the same Wi-Fi as this Mac, then run again."
		echo "If it keeps failing, plug it in by USB once to refresh the pairing."
		exit 1
	fi

	echo "Installing on $DEVICE_ID..."
	if ! install_on_device "$app_bundle"; then
		echo "Install failed. Unlock the iPhone, keep the screen on, and run again."
		exit 1
	fi

	echo "Launching $APP_ID..."
	local launch_args=(device process launch --terminate-existing --device "$DEVICE_ID")
	[[ "$CONSOLE" == true ]] && launch_args+=(--console)
	if ! output="$(xcrun devicectl "${launch_args[@]}" "$APP_ID" 2>&1)"; then
		if [[ "$output" == *Locked* || "$output" == *locked* ]]; then
			echo "The iPhone is locked, so iOS refused to open the app. It is installed; unlock and run again."
		else
			printf '%s\n' "$output"
		fi
		exit 1
	fi
	printf '%s\n' "$output"
	echo "Done."
}

case "$TARGET" in
	sim) run_sim ;;
	device) run_device ;;
esac
