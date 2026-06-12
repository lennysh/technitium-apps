#!/bin/bash
# Shared configuration and helpers for Technitium custom app build scripts.
# Override paths in scripts/local.env (see local.env.example).

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APPS_REPO="$(cd "${SCRIPT_DIR}/.." && pwd)"
APPS_REPO_NAME="$(basename "${APPS_REPO}")"

if [ -f "${SCRIPT_DIR}/local.env" ]; then
	# shellcheck source=/dev/null
	source "${SCRIPT_DIR}/local.env"
fi

WORKSPACE_ROOT="${TECHNITIUM_WORKSPACE_ROOT:-$(cd "${APPS_REPO}/.." && pwd)}"
DOTNET_SDK_IMAGE="${DOTNET_SDK_IMAGE:-mcr.microsoft.com/dotnet/sdk:10.0}"

# --- path resolution -----------------------------------------------------------

_find_dns_server_root() {
	local name
	for name in DnsServer TechnitiumDnsServer-fork TechnitiumDnsServer; do
		if [ -d "${WORKSPACE_ROOT}/${name}/DnsServerCore.ApplicationCommon" ]; then
			echo "${WORKSPACE_ROOT}/${name}"
			return 0
		fi
	done
	echo "${WORKSPACE_ROOT}/DnsServer"
}

DNS_SERVER_ROOT="${TECHNITIUM_DNS_SERVER_ROOT:-$(_find_dns_server_root)}"
TECHNITIUM_LIB_DIR="${TECHNITIUM_LIBRARY_ROOT:-${WORKSPACE_ROOT}/TechnitiumLibrary}"

# --- helpers -------------------------------------------------------------------

tfm_from_csproj() {
	local csproj="$1"
	[ -f "${csproj}" ] || return 0
	grep -m1 '<TargetFramework>' "${csproj}" | sed -E 's/.*<TargetFramework>([^<]+)<\/TargetFramework>.*/\1/'
}

list_available_apps() {
	echo "Available apps:"
	echo ""
	local app_dir app_name
	for app_dir in "${APPS_REPO}"/*/; do
		[ -d "${app_dir}" ] || continue
		app_name="$(basename "${app_dir}")"
		[ -f "${app_dir}/${app_name}.csproj" ] || continue
		echo "  - ${app_name}"
	done
}

foreach_app() {
	local app_dir app_name
	for app_dir in "${APPS_REPO}"/*/; do
		[ -d "${app_dir}" ] || continue
		app_name="$(basename "${app_dir}")"
		[ -f "${app_dir}/${app_name}.csproj" ] || continue
		"$@" "${app_name}" "${app_dir}"
	done
}

validate_layout() {
	local ok=true

	if [ ! -d "${DNS_SERVER_ROOT}/DnsServerCore.ApplicationCommon" ]; then
		echo "Error: DnsServerCore.ApplicationCommon not found at:"
		echo "  ${DNS_SERVER_ROOT}/DnsServerCore.ApplicationCommon"
		echo ""
		echo "Clone Technitium DNS Server next to this repo, or set TECHNITIUM_DNS_SERVER_ROOT in scripts/local.env."
		ok=false
	fi

	if [ ! -d "${TECHNITIUM_LIB_DIR}" ]; then
		echo "Error: TechnitiumLibrary not found at:"
		echo "  ${TECHNITIUM_LIB_DIR}"
		echo ""
		echo "Clone TechnitiumLibrary next to this repo, or set TECHNITIUM_LIBRARY_ROOT in scripts/local.env."
		ok=false
	fi

	if [ "${ok}" = false ]; then
		echo ""
		echo "Expected workspace layout:"
		echo "  ${WORKSPACE_ROOT}/"
		echo "    ${APPS_REPO_NAME}/     ← this repository"
		echo "    DnsServer/             ← git clone TechnitiumSoftware/DnsServer"
		echo "    TechnitiumLibrary/     ← git clone TechnitiumSoftware/TechnitiumLibrary"
		exit 1
	fi
}

validate_tfm_alignment() {
	local dns_tfm lib_tfm
	dns_tfm="$(tfm_from_csproj "${DNS_SERVER_ROOT}/DnsServerCore.ApplicationCommon/DnsServerCore.ApplicationCommon.csproj")"
	lib_tfm="$(tfm_from_csproj "${TECHNITIUM_LIB_DIR}/TechnitiumLibrary/TechnitiumLibrary.csproj")"

	[ -n "${dns_tfm}" ] && [ -n "${lib_tfm}" ] || return 0

	if [ "${dns_tfm}" != "${lib_tfm}" ]; then
		echo "Error: .NET target framework mismatch."
		echo "  DnsServer ApplicationCommon: ${dns_tfm}"
		echo "  TechnitiumLibrary:             ${lib_tfm}"
		echo ""
		echo "Sync both repositories to the same Technitium release, then run:"
		echo "  ./build-technitium-library.sh"
		exit 1
	fi
}

# --- build environment ---------------------------------------------------------

use_local_dotnet() {
	command -v dotnet &>/dev/null
}

init_container_runtime() {
	if command -v podman &>/dev/null; then
		CONTAINER_CMD="podman"
		CONTAINER_VOLUME_RW="rw,z"
	elif command -v docker &>/dev/null; then
		CONTAINER_CMD="docker"
		CONTAINER_VOLUME_RW="rw"
	else
		echo "Error: Install .NET SDK 10 or Docker/Podman."
		exit 1
	fi
}

require_build_toolchain() {
	if use_local_dotnet; then
		USE_CONTAINER=false
		echo "Using local .NET SDK"
	else
		USE_CONTAINER=true
		init_container_runtime
		echo "Using container: ${DOTNET_SDK_IMAGE}"
	fi
}

run_sdk_in_app() {
	local app_name="$1"
	shift
	local host_dir="${APPS_REPO}/${app_name}"
	if [ "${USE_CONTAINER}" = true ]; then
		${CONTAINER_CMD} run --rm \
			-v "${WORKSPACE_ROOT}:/workspace:${CONTAINER_VOLUME_RW}" \
			"${DOTNET_SDK_IMAGE}" \
			sh -c "set -e; cd \"/workspace/${APPS_REPO_NAME}/${app_name}\"; $*"
	else
		( cd "${host_dir}" && eval "$@" )
	fi
}

run_sdk_in_library() {
	local project_rel="$1"
	if [ "${USE_CONTAINER}" = true ]; then
		${CONTAINER_CMD} run --rm \
			-e NUGET_REQUEST_TIMEOUT=300000 \
			-v "${TECHNITIUM_LIB_DIR}:/workspace:${CONTAINER_VOLUME_RW}" \
			"${DOTNET_SDK_IMAGE}" \
			sh -c "cd /workspace && dotnet build ${project_rel} -c Release --no-incremental"
	else
		export NUGET_REQUEST_TIMEOUT=300000
		( cd "${TECHNITIUM_LIB_DIR}" && dotnet build "${project_rel}" -c Release --no-incremental )
	fi
}

ensure_library_built() {
	if [ -f "${TECHNITIUM_LIB_DIR}/bin/TechnitiumLibrary.dll" ]; then
		return 0
	fi
	echo "TechnitiumLibrary not built yet; building now..."
	"${SCRIPT_DIR}/build-technitium-library.sh"
}

ensure_mail_library_built() {
	local csproj="$1"
	grep -q 'TechnitiumLibrary.Net.Mail' "${csproj}" 2>/dev/null || return 0
	[ -f "${TECHNITIUM_LIB_DIR}/bin/TechnitiumLibrary.Net.Mail.dll" ] && return 0
	[ -f "${TECHNITIUM_LIB_DIR}/TechnitiumLibrary.Net.Mail/TechnitiumLibrary.Net.Mail.csproj" ] || return 0

	echo "Building TechnitiumLibrary.Net.Mail..."
	require_build_toolchain
	if [ "${USE_CONTAINER}" = true ]; then
		${CONTAINER_CMD} run --rm \
			-v "${TECHNITIUM_LIB_DIR}:/workspace:${CONTAINER_VOLUME_RW}" \
			"${DOTNET_SDK_IMAGE}" \
			sh -c "cd /workspace && dotnet build TechnitiumLibrary.Net.Mail/TechnitiumLibrary.Net.Mail.csproj -c Release"
	else
		( cd "${TECHNITIUM_LIB_DIR}" && dotnet build TechnitiumLibrary.Net.Mail/TechnitiumLibrary.Net.Mail.csproj -c Release )
	fi
}
