[ ! -d '/agent/repos/voting-sim' ] || cd '/agent/repos/voting-sim' || exit $?
# Project bootstrap: Git LFS checkout and one Unity batchmode import so Library/ exists.
# .cursor/environment.json inlines this file; regenerate it after edits.
# Library/ is gitignored. A missing Unity license fails this script with setup instructions.
# Profiles (workers):
#   batchmode  — this script: xvfb-run unity -batchmode -nographics -quit …
#   headed     — DISPLAY=:1 + software GL + -force-glcore (Scene Unlit / GUI). See unity-cloud-agent skill.
# License: Access token unavailable warnings are OK when log shows Unity Personal / Successfully updated license.
# Treat as hard fail only: No valid Unity Editor license / Licensing initialization failed / Failed to activate.
set -euo pipefail

export UNITY_THISISABUILDMACHINE=1

# Unity's asset database asks for 1 GiB of /dev/shm and aborts when the mount is smaller.
ensure_shared_memory() {
  local need=$((2 * 1024 * 1024 * 1024))
  local have
  have="$(df -B1 --output=size /dev/shm | tail -n 1 | tr -d ' ')"
  if [[ "${have}" -lt "${need}" ]]; then
    sudo mount -o remount,size=2G /dev/shm
  fi
}

ensure_shared_memory

git lfs install --skip-repo
env -u GIT_LFS_SKIP_SMUDGE git lfs pull

if ! command -v unity >/dev/null 2>&1; then
  echo "unity is not on PATH. baseInstall should link /usr/local/bin/unity to /opt/unity/6000.6.6f1/Editor/Unity." >&2
  exit 127
fi

write_license_file() {
  local dest="$1"
  umask 077
  if printf '%s' "${UNITY_LICENSE}" | grep -q '<root>'; then
    printf '%s\n' "${UNITY_LICENSE}" >"${dest}"
  else
    printf '%s' "${UNITY_LICENSE}" | base64 -d >"${dest}"
  fi
  if ! grep -q '<root>' "${dest}"; then
    echo "UNITY_LICENSE is set but is not a Unity .ulf document (raw XML or base64)." >&2
    rm -f "${dest}"
    exit 1
  fi
}

activate_license() {
  local log="/tmp/unity-license.log"
  : >"${log}"
  local code=0
  if [[ -n "${UNITY_LICENSE:-}" ]]; then
    local lic="/tmp/Unity_lic.ulf"
    write_license_file "${lic}"
    set +e
    xvfb-run -a unity -batchmode -nographics -quit -manualLicenseFile "${lic}" -logFile "${log}"
    code=$?
    set -e
  elif [[ -n "${UNITY_EMAIL:-}" && -n "${UNITY_PASSWORD:-}" && -z "${UNITY_SERIAL:-}" ]]; then
    local client="/opt/unity/6000.6.6f1/Editor/Data/Resources/Licensing/Client/Unity.Licensing.Client"
    if [[ ! -x "${client}" ]]; then
      echo "Unity Licensing Client is missing at ${client}" >&2
      exit 1
    fi
    set +e
    "${client}" --activate-all --include-personal \
      --username "${UNITY_EMAIL}" \
      --password "${UNITY_PASSWORD}" >"${log}" 2>&1
    code=$?
    set -e
  elif [[ -n "${UNITY_SERIAL:-}" && -n "${UNITY_EMAIL:-}" && -n "${UNITY_PASSWORD:-}" ]]; then
    set +e
    xvfb-run -a unity -batchmode -nographics -quit \
      -serial "${UNITY_SERIAL}" \
      -username "${UNITY_EMAIL}" \
      -password "${UNITY_PASSWORD}" \
      -logFile "${log}"
    code=$?
    set -e
  elif [[ -n "${UNITY_SERIAL:-}" || -n "${UNITY_EMAIL:-}" || -n "${UNITY_PASSWORD:-}" ]]; then
    echo "Personal activation needs both UNITY_EMAIL and UNITY_PASSWORD. A serial activation needs UNITY_SERIAL as well." >&2
    exit 1
  else
    return 0
  fi
  if [[ "${code}" -ne 0 ]]; then
    explain_license
    echo "Unity license activation failed with exit ${code}. Log: ${log}" >&2
    exit "${code}"
  fi
}

license_missing() {
  local log="$1"
  grep -E -q 'No valid Unity Editor license found|Licensing initialization failed|Failed to activate|does not exist or is not a valid Unity license|No sufficient permissions while processing ULF' "${log}"
}

explain_license() {
  cat >&2 <<'EOF'
Unity batchmode needs an activated Editor license. Add Cloud Agent secrets, then rerun the environment install:

  UNITY_EMAIL and UNITY_PASSWORD
      Unity ID for a Personal seat. The install calls Unity.Licensing.Client
      --activate-all --include-personal. No serial is required.

  UNITY_SERIAL plus the same email and password
      Named-user or serial activation.

  UNITY_LICENSE
      A .ulf file, raw XML or base64.

Do not commit the license file.
EOF
}

# Pre-accept headed Editor Software Terms (Terms-<md5 of UnityEditorSoftwareTerms.rtf>).
# Same helper as cloud-start.sh — keeps batchmode VMs ready for later headed Scene work.
accept_unity_software_terms() {
  local terms_rtf="/opt/unity/6000.6.6f1/Editor/Data/Resources/UnityEditorSoftwareTerms.rtf"
  local prefs_dir="${HOME}/.local/share/unity3d"
  local prefs="${prefs_dir}/prefs"
  [[ -f "${terms_rtf}" ]] || return 0
  local md5
  md5="$(md5sum "${terms_rtf}" | awk '{print $1}')"
  [[ -n "${md5}" ]] || return 0
  local key="Terms-${md5}"
  mkdir -p "${prefs_dir}"
  if [[ ! -f "${prefs}" ]]; then
    printf '%s\n' \
      '<unity_prefs version_major="1" version_minor="1">' \
      "	<pref name=\"${key}\" type=\"int\">1</pref>" \
      '</unity_prefs>' >"${prefs}"
    return 0
  fi
  if grep -q "name=\"${key}\"" "${prefs}"; then
    sed -i "s|<pref name=\"${key}\" type=\"int\">[0-9]*</pref>|<pref name=\"${key}\" type=\"int\">1</pref>|" "${prefs}"
    return 0
  fi
  if grep -q '</unity_prefs>' "${prefs}"; then
    sed -i "s|</unity_prefs>|	<pref name=\"${key}\" type=\"int\">1</pref>\n</unity_prefs>|" "${prefs}"
  else
    printf '%s\n' \
      '<unity_prefs version_major="1" version_minor="1">' \
      "	<pref name=\"${key}\" type=\"int\">1</pref>" \
      '</unity_prefs>' >"${prefs}"
  fi
}
accept_unity_software_terms

activate_license

import_log="/tmp/unity-project-import.log"
: >"${import_log}"
set +e
xvfb-run -a unity \
  -batchmode \
  -nographics \
  -quit \
  -projectPath "${PWD}" \
  -logFile "${import_log}"
code=$?
set -e

if [[ "${code}" -ne 0 ]]; then
  if license_missing "${import_log}" || license_missing /tmp/unity-license.log; then
    explain_license
  fi
  echo "Unity batchmode failed with exit ${code}. Log: ${import_log}" >&2
  tail -n 60 "${import_log}" >&2 || true
  exit "${code}"
fi

if grep -E -q 'error CS[0-9]+' "${import_log}"; then
  echo "Unity imported the project but C# compilation reported errors:" >&2
  grep -E 'error CS[0-9]+' "${import_log}" | head -n 40 >&2
  exit 1
fi

if [[ ! -d "${PWD}/Library" ]]; then
  echo "Unity exited 0 but did not create Library/." >&2
  exit 1
fi

echo "Unity project import finished. Library is at ${PWD}/Library"
