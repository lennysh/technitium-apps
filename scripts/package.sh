#!/bin/bash
# Create an install zip for one built app (Release output at zip root).
#
# Usage: ./package.sh <APP_NAME>

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=config.sh
source "${SCRIPT_DIR}/config.sh"

if [ -z "${1:-}" ]; then
	echo "Usage: $0 <APP_NAME>"
	echo ""
	list_available_apps
	exit 1
fi

APP_NAME="$1"
APP_DIR="${APPS_REPO}/${APP_NAME}"
RELEASE_DIR="${APP_DIR}/bin/Release"
ZIP_PATH="${APP_DIR}/${APP_NAME}.zip"
TEMP_DIR="$(mktemp -d)"

cleanup() { rm -rf "${TEMP_DIR}"; }
trap cleanup EXIT

[ -d "${APP_DIR}" ] || { echo "Error: unknown app '${APP_NAME}'"; exit 1; }
[ -d "${RELEASE_DIR}" ] || { echo "Error: ${RELEASE_DIR} not found — run ./build.sh ${APP_NAME} first"; exit 1; }
[ -f "${RELEASE_DIR}/${APP_NAME}.dll" ] || { echo "Error: ${APP_NAME}.dll missing in Release output"; exit 1; }

echo "Packaging ${APP_NAME}..."
cp -a "${RELEASE_DIR}/." "${TEMP_DIR}/"

[ -f "${ZIP_PATH}" ] && rm -f "${ZIP_PATH}"

( cd "${TEMP_DIR}" && zip -qr "${ZIP_PATH}" . )

echo "✓ ${ZIP_PATH} ($(du -h "${ZIP_PATH}" | cut -f1))"
