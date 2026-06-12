#!/bin/bash
# Build TechnitiumLibrary (optional) and every app in this repository.
#
# Usage: ./build-all.sh [--skip-library]

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=config.sh
source "${SCRIPT_DIR}/config.sh"

SKIP_LIBRARY=false
[ "${1:-}" = "--skip-library" ] && SKIP_LIBRARY=true

validate_layout
validate_tfm_alignment

[ "${SKIP_LIBRARY}" = true ] || "${SCRIPT_DIR}/build-technitium-library.sh"

BUILT=0
FAILED=0

build_one() {
	local app_name="$1"
	echo ""
	echo "========================================"
	echo "Building ${app_name}..."
	echo "========================================"
	if "${SCRIPT_DIR}/build.sh" "${app_name}"; then
		BUILT=$((BUILT + 1))
	else
		FAILED=$((FAILED + 1))
	fi
}

foreach_app build_one

echo ""
echo "Build summary: ${BUILT} succeeded, ${FAILED} failed"
[ "${FAILED}" -eq 0 ]
