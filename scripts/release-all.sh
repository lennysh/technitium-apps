#!/bin/bash
# Build library + all apps, then create install zips.
#
# Usage: ./release-all.sh [--skip-library]

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=config.sh
source "${SCRIPT_DIR}/config.sh"

list_zip() {
	local app_name="$1"
	local app_dir="$2"
	local zip="${app_dir}/${app_name}.zip"
	[ -f "${zip}" ] && echo "  ${zip}"
}

"${SCRIPT_DIR}/build-all.sh" "$@"
"${SCRIPT_DIR}/package-all.sh"

echo ""
echo "Release artifacts:"
foreach_app list_zip
