# Per-boot: Unity's asset database needs slightly more than 1 GiB of /dev/shm.
# The install remount does not survive the environment snapshot.
set -euo pipefail

need=$((2 * 1024 * 1024 * 1024))
have="$(df -B1 --output=size /dev/shm | tail -n 1 | tr -d ' ')"
if [[ "${have}" -lt "${need}" ]]; then
  sudo mount -o remount,size=2G /dev/shm
fi
