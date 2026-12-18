# Per-boot: Unity's asset database needs slightly more than 1 GiB of /dev/shm.
# Also re-apply software-GL defaults and clear a stale UnityLockfile if no Editor is alive.
# The install remount does not survive the environment snapshot.
set -euo pipefail

need=$((2 * 1024 * 1024 * 1024))
have="$(df -B1 --output=size /dev/shm | tail -n 1 | tr -d ' ')"
if [[ "${have}" -lt "${need}" ]]; then
  sudo mount -o remount,size=2G /dev/shm
fi

export UNITY_THISISABUILDMACHINE="${UNITY_THISISABUILDMACHINE:-1}"
export UNITY_FORCE_SOFTWARE_GL="${UNITY_FORCE_SOFTWARE_GL:-1}"
export LIBGL_ALWAYS_SOFTWARE="${LIBGL_ALWAYS_SOFTWARE:-1}"
export GALLIUM_DRIVER="${GALLIUM_DRIVER:-llvmpipe}"
export SDL_VIDEODRIVER="${SDL_VIDEODRIVER:-x11}"

PROJECT_ROOT="/agent/repos/voting-sim"
LOCKFILE="${PROJECT_ROOT}/Temp/UnityLockfile"
if [[ -f "${LOCKFILE}" ]]; then
  if ! pgrep -f '/opt/unity/6000.6.6f1/Editor/Unity' >/dev/null 2>&1; then
    rm -f "${LOCKFILE}"
  fi
fi

# Pre-accept Unity Editor Software Terms for headed launches.
# Headed Editor shows a modal keyed by MD5(UnityEditorSoftwareTerms.rtf) as
# Terms-<md5> in ~/.local/share/unity3d/prefs. Without this, Cloud Agents stall
# on "Unity Editor Software Terms" until someone clicks Accept.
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
    # Force accepted=1 even if a prior run left 0.
    sed -i "s|<pref name=\"${key}\" type=\"int\">[0-9]*</pref>|<pref name=\"${key}\" type=\"int\">1</pref>|" "${prefs}"
    return 0
  fi
  # Insert before closing tag when present; otherwise append a minimal prefs doc.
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
