cd /tmp
# Long-lived toolchain for voting-sim Cloud Agents: Unity 6000.6.6f1, .NET 8 SDK, Blender 4.5, Git LFS.
# .cursor/environment.json inlines this file; regenerate it after edits.
# Idempotent. Starts in /tmp so package installs are not subject to a repository package manager.
set -euo pipefail

UNITY_VERSION=6000.6.6f1
UNITY_CHANGESET=d20c9ac777da
UNITY_ROOT="/opt/unity/${UNITY_VERSION}"
UNITY_BASE="https://download.unity3d.com/download_unity/${UNITY_CHANGESET}"
CACHE="/var/tmp/voting-sim-toolchain"
DOTNET_VERSION=8.0.428
DOTNET_URL="https://builds.dotnet.microsoft.com/dotnet/Sdk/${DOTNET_VERSION}/dotnet-sdk-${DOTNET_VERSION}-linux-x64.tar.gz"
BLENDER_VERSION=4.5.17
BLENDER_URL="https://download.blender.org/release/Blender4.5/blender-${BLENDER_VERSION}-linux-x64.tar.xz"

export DEBIAN_FRONTEND=noninteractive

sudo DEBIAN_FRONTEND=noninteractive apt-get update
sudo DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
  ca-certificates \
  curl \
  git \
  git-lfs \
  xz-utils \
  unzip \
  cpio \
  libarchive-tools \
  p7zip-full \
  libgtk-3-0t64 \
  libnss3 \
  libxss1 \
  libasound2t64 \
  libglu1-mesa \
  libxi6 \
  libxcursor1 \
  libxrandr2 \
  libxinerama1 \
  libxtst6 \
  libglib2.0-0t64 \
  libdbus-1-3 \
  libx11-6 \
  libxext6 \
  libxrender1 \
  libsm6 \
  libgbm1 \
  libgl1 \
  libgl1-mesa-dri \
  libvulkan1 \
  mesa-vulkan-drivers \
  mesa-utils \
  xvfb \
  libicu74 \
  libssl3t64 \
  libxfixes3 \
  libxxf86vm1 \
  libxkbcommon0 \
  libcap2 \
  libncurses6 \
  zlib1g \
  libfontconfig1

sudo git lfs install --system

mkdir -p "${CACHE}"

download_checked() {
  local url="$1"
  local dest="$2"
  local md5="$3"
  if [[ -f "${dest}" ]] && echo "${md5}  ${dest}" | md5sum -c -; then
    return 0
  fi
  rm -f "${dest}"
  curl -fL --retry 5 --retry-delay 2 -o "${dest}.partial" "${url}"
  mv "${dest}.partial" "${dest}"
  echo "${md5}  ${dest}" | md5sum -c -
}

if [[ ! -x "${UNITY_ROOT}/Editor/Unity" ]]; then
  sudo mkdir -p "${UNITY_ROOT}"
  download_checked \
    "${UNITY_BASE}/LinuxEditorInstaller/Unity.tar.xz" \
    "${CACHE}/Unity.tar.xz" \
    "28a3d96a8cf2bca7389939cc940c1bec"
  sudo tar -C "${UNITY_ROOT}" -xf "${CACHE}/Unity.tar.xz"
fi

IL2CPP_MARK="${UNITY_ROOT}/Editor/Data/PlaybackEngines/LinuxStandaloneSupport/il2cpp/unityaot/x64/revision.txt"
if [[ ! -f "${IL2CPP_MARK}" ]]; then
  download_checked \
    "${UNITY_BASE}/LinuxEditorTargetInstaller/UnitySetup-Linux-IL2CPP-Support-for-Editor-${UNITY_VERSION}.tar.xz" \
    "${CACHE}/Linux-IL2CPP.tar.xz" \
    "e5b010f5edefdf885bbce12c5463db4a"
  sudo tar -C "${UNITY_ROOT}" -xf "${CACHE}/Linux-IL2CPP.tar.xz"
fi

# Unity publishes Windows Build Support (Mono) for the Linux Editor as a macOS .pkg.
# The gzip cpio payload is the WindowsStandaloneSupport tree (Variations/win64_player_*).
# There is no Linux tar.xz and no Windows IL2CPP module for this Editor host.
WIN_MARK="${UNITY_ROOT}/Editor/Data/PlaybackEngines/WindowsStandaloneSupport/Variations/win64_player_nondevelopment_mono/WindowsPlayer.exe"
if [[ ! -f "${WIN_MARK}" ]]; then
  download_checked \
    "${UNITY_BASE}/MacEditorTargetInstaller/UnitySetup-Windows-Mono-Support-for-Editor-${UNITY_VERSION}.pkg" \
    "${CACHE}/Windows-Mono.pkg" \
    "acea6780b862de8d8186bff86c30c636"
  work="$(mktemp -d)"
  bsdtar -xf "${CACHE}/Windows-Mono.pkg" -C "${work}"
  payload="$(find "${work}" -type f -name 'Payload' | head -n 1)"
  if [[ -z "${payload}" ]]; then
    echo "Windows build-support package has no Payload." >&2
    exit 1
  fi
  sudo mkdir -p "${UNITY_ROOT}/Editor/Data/PlaybackEngines/WindowsStandaloneSupport"
  gzip -dc "${payload}" | sudo cpio -id --quiet --directory="${UNITY_ROOT}/Editor/Data/PlaybackEngines/WindowsStandaloneSupport"
  rm -rf "${work}"
fi

printf '%s\n' "${UNITY_VERSION} (${UNITY_CHANGESET})" | sudo tee "${UNITY_ROOT}/version.txt" >/dev/null

sudo tee /usr/local/bin/unity >/dev/null <<'EOF'
#!/bin/bash
set -euo pipefail
ROOT=/opt/unity/6000.6.6f1
EDITOR="${ROOT}/Editor/Unity"
if [[ ! -x "${EDITOR}" ]]; then
  echo "Unity Editor is not installed at ${EDITOR}" >&2
  exit 127
fi

case "${1:-}" in
  --version|-version)
    cat "${ROOT}/version.txt"
    exit 0
    ;;
  --help|-h|help)
    cat <<'USAGE'
voting-sim unity wrapper → Unity Editor 6000.6.6f1

This is NOT the Unity Technologies multi-command CLI (unity command / unity projects …).
Never probe the Editor with bare flags that start the GUI; --help is handled here only.

Quick checks:
  unity --version

Batchmode (import / tests / -executeMethod after a clean compile):
  unity -batchmode -nographics -quit -projectPath /agent/repos/voting-sim -logFile /tmp/unity.log

Headed Scene View (software GL on Cloud Agents):
  export DISPLAY=:1 LIBGL_ALWAYS_SOFTWARE=1 GALLIUM_DRIVER=llvmpipe SDL_VIDEODRIVER=x11
  export UNITY_THISISABUILDMACHINE=1
  unity -force-glcore -projectPath /agent/repos/voting-sim -logFile /tmp/unity-editor.log

Optional: set UNITY_FORCE_SOFTWARE_GL=1 to auto-prepend -force-glcore when missing.
USAGE
    exit 0
    ;;
esac

args=("$@")
if [[ "${UNITY_FORCE_SOFTWARE_GL:-}" == "1" ]]; then
  has_gl=0
  for a in "${args[@]+"${args[@]}"}"; do
    [[ "$a" == "-force-glcore" || "$a" == "-force-opengl" ]] && has_gl=1
  done
  if [[ "$has_gl" -eq 0 ]]; then
    args=(-force-glcore "${args[@]+"${args[@]}"}")
  fi
fi

exec "${EDITOR}" "${args[@]+"${args[@]}"}"
EOF
sudo chmod 755 /usr/local/bin/unity

sudo tee /etc/profile.d/unity-cloud.sh >/dev/null <<'EOF'
# voting-sim Cloud Agent defaults (software GL / headed Editor)
export UNITY_THISISABUILDMACHINE="${UNITY_THISISABUILDMACHINE:-1}"
export UNITY_FORCE_SOFTWARE_GL="${UNITY_FORCE_SOFTWARE_GL:-1}"
# DISPLAY is set by the desktop session; do not hardcode here if unset.
export LIBGL_ALWAYS_SOFTWARE="${LIBGL_ALWAYS_SOFTWARE:-1}"
export GALLIUM_DRIVER="${GALLIUM_DRIVER:-llvmpipe}"
export SDL_VIDEODRIVER="${SDL_VIDEODRIVER:-x11}"
EOF
sudo chmod 644 /etc/profile.d/unity-cloud.sh

if ! /usr/local/bin/dotnet --list-sdks 2>/dev/null | grep -q "^${DOTNET_VERSION} "; then
  if [[ ! -f "${CACHE}/dotnet-sdk.tar.gz" ]]; then
    curl -fL --retry 5 --retry-delay 2 -o "${CACHE}/dotnet-sdk.tar.gz.partial" "${DOTNET_URL}"
    mv "${CACHE}/dotnet-sdk.tar.gz.partial" "${CACHE}/dotnet-sdk.tar.gz"
  fi
  sudo mkdir -p /usr/share/dotnet
  sudo tar -C /usr/share/dotnet -xzf "${CACHE}/dotnet-sdk.tar.gz"
  sudo ln -sfn /usr/share/dotnet/dotnet /usr/local/bin/dotnet
fi

if [[ ! -x "/opt/blender-${BLENDER_VERSION}-linux-x64/blender" ]]; then
  if [[ ! -f "${CACHE}/blender.tar.xz" ]]; then
    curl -fL --retry 5 --retry-delay 2 -o "${CACHE}/blender.tar.xz.partial" "${BLENDER_URL}"
    mv "${CACHE}/blender.tar.xz.partial" "${CACHE}/blender.tar.xz"
  fi
  sudo tar -C /opt -xf "${CACHE}/blender.tar.xz"
fi
sudo ln -sfn "/opt/blender-${BLENDER_VERSION}-linux-x64/blender" /usr/local/bin/blender

unity --version
dotnet --version
blender -b --version
git lfs version
test -f "${IL2CPP_MARK}"
test -f "${WIN_MARK}"
