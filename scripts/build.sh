#!/bin/bash
# Build one app from this repository.
#
# Usage: ./build.sh <APP_NAME>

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
CSPROJ="${APP_DIR}/${APP_NAME}.csproj"

[ -d "${APP_DIR}" ] || { echo "Error: unknown app '${APP_NAME}'"; list_available_apps; exit 1; }
[ -f "${CSPROJ}" ] || { echo "Error: missing ${CSPROJ}"; exit 1; }

validate_layout
validate_tfm_alignment
require_build_toolchain
ensure_library_built
ensure_mail_library_built "${CSPROJ}"

echo "Building ${APP_NAME}"
echo "  DNS server: ${DNS_SERVER_ROOT}"
echo "  Library:    ${TECHNITIUM_LIB_DIR}"
echo ""

if run_sdk_in_app "${APP_NAME}" "dotnet build \"${APP_NAME}.csproj\" -c Release"; then
	echo ""
	echo "✓ ${APP_DIR}/bin/Release/${APP_NAME}.dll"
else
	echo ""
	echo "✗ Build failed"
	exit 1
fi
