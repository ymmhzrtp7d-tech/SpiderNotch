#!/bin/bash
# ────────────────────────────────────────────────────────────────────
#  Builds SpiderNotch for Windows (x64) on this Mac, to try on a PC:
#
#     bash scripts/build-windows.sh
#
#  Makes:
#    build/windows/publish/                the app folder (SpiderNotch.exe + files)
#    dist/windows/SpiderNotch-win-Setup.exe   the installer (no admin needed)
#    dist/windows/SpiderNotch-win-Portable.zip  the same app, without installing
#
#  Needs the .NET 10 SDK (https://dot.net, or in ~/.dotnet). The installer is
#  made with Velopack's vpk tool, which this script installs into build/tools
#  the first time. Builds made here aren't code-signed: Windows SmartScreen
#  asks once (More info → Run anyway). Official releases are built by GitHub
#  Actions (.github/workflows/release.yml), not by this script.
# ────────────────────────────────────────────────────────────────────
set -euo pipefail
cd "$(dirname "$0")/.." || exit 1

VPK_VERSION="1.2.161"   # keep in step with windows/src/SpiderNotch.Windows/SpiderNotch.Windows.csproj

if command -v dotnet >/dev/null 2>&1; then
  DOTNET="$(command -v dotnet)"
elif [ -x "$HOME/.dotnet/dotnet" ]; then
  DOTNET="$HOME/.dotnet/dotnet"
else
  echo "The .NET 10 SDK isn't installed. Get it from https://dot.net (or: curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0)." >&2
  exit 1
fi
if ! "$DOTNET" --list-sdks | grep -q '^10\.'; then
  echo "SpiderNotch for Windows needs the .NET 10 SDK; this one has:" >&2
  "$DOTNET" --list-sdks >&2
  exit 1
fi
DOTNET_ROOT="$(dirname "$DOTNET")"
# A symlinked dotnet (Homebrew) lives elsewhere: follow it.
if [ -L "$DOTNET" ]; then
  DOTNET_ROOT="$(cd "$(dirname "$DOTNET")" && cd "$(dirname "$(readlink "$DOTNET")")" && pwd)"
fi
export DOTNET_ROOT DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

VERSION="$(tr -d ' \r\n' < VERSION)"
echo "==> SpiderNotch for Windows $VERSION"

echo "==> Shared logic tests"
"$DOTNET" run --project windows/tests/SpiderNotch.Core.Tests --configuration Release | tail -n 1

echo "==> Building the app (self-contained, x64)"
rm -rf build/windows/publish
"$DOTNET" publish windows/src/SpiderNotch.Windows --configuration Release --runtime win-x64 \
  --self-contained true --output build/windows/publish --nologo --verbosity quiet

VPK="build/tools/vpk/vpk"
if [ ! -x "$VPK" ]; then
  echo "==> Installing Velopack's vpk $VPK_VERSION (once)"
  "$DOTNET" tool install vpk --version "$VPK_VERSION" --tool-path build/tools/vpk >/dev/null
fi

echo "==> Making the installer and the portable zip"
rm -rf build/windows/releases
"$VPK" "[win]" pack --packId SpiderNotch --packVersion "$VERSION" --packDir build/windows/publish \
  --mainExe SpiderNotch.exe --runtime win-x64 --channel win --packTitle SpiderNotch --packAuthors SpiderNotch \
  --icon windows/src/SpiderNotch.Windows/Assets/SpiderNotch.ico --shortcuts StartMenuRoot \
  --outputDir build/windows/releases

mkdir -p dist/windows
cp build/windows/releases/SpiderNotch-win-Setup.exe build/windows/releases/SpiderNotch-win-Portable.zip dist/windows/
echo
echo "Done:"
ls -lh dist/windows
echo
echo "Copy SpiderNotch-win-Setup.exe to a Windows 10/11 PC and open it."
