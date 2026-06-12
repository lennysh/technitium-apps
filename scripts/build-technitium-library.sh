#!/bin/bash
# Build TechnitiumLibrary DLLs required by apps in this repository.
#
# Usage: ./build-technitium-library.sh

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=config.sh
source "${SCRIPT_DIR}/config.sh"

validate_layout
validate_tfm_alignment
require_build_toolchain

echo "Building TechnitiumLibrary at ${TECHNITIUM_LIB_DIR}"
echo ""

LIBRARY_PROJECTS=(
	TechnitiumLibrary/TechnitiumLibrary.csproj
	TechnitiumLibrary.ByteTree/TechnitiumLibrary.ByteTree.csproj
	TechnitiumLibrary.IO/TechnitiumLibrary.IO.csproj
	TechnitiumLibrary.Net/TechnitiumLibrary.Net.csproj
	TechnitiumLibrary.Net.Mail/TechnitiumLibrary.Net.Mail.csproj
)

for project in "${LIBRARY_PROJECTS[@]}"; do
	[ -f "${TECHNITIUM_LIB_DIR}/${project}" ] || continue
	name="$(basename "${project}" .csproj)"
	echo "→ ${name}"
	run_sdk_in_library "${project}"
done

echo ""
echo "Done. Output: ${TECHNITIUM_LIB_DIR}/bin/"
