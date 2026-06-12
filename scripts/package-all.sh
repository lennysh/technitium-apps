#!/bin/bash
# Create install zips for every built app.
#
# Usage: ./package-all.sh

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=config.sh
source "${SCRIPT_DIR}/config.sh"

PACKAGED=0
FAILED=0
SKIPPED=0

package_one() {
	local app_name="$1"
	local app_dir="$2"

	if [ ! -f "${app_dir}/bin/Release/${app_name}.dll" ]; then
		echo "⚠ Skipping ${app_name} (not built)"
		SKIPPED=$((SKIPPED + 1))
		return 0
	fi

	echo ""
	echo "Packaging ${app_name}..."
	if "${SCRIPT_DIR}/package.sh" "${app_name}"; then
		PACKAGED=$((PACKAGED + 1))
	else
		FAILED=$((FAILED + 1))
	fi
}

foreach_app package_one

echo ""
echo "Package summary: ${PACKAGED} packaged, ${FAILED} failed, ${SKIPPED} skipped"
[ "${FAILED}" -eq 0 ]
