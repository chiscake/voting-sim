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
