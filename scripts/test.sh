#!/bin/bash
# ────────────────────────────────────────────────────────────────────
#  Runs every automatic check. Used by GitHub Actions on every push, and
#  safe to run on your Mac:   bash scripts/test.sh
#
#   1. Info.plist, entitlements and Library.json are valid
#   2. The shell scripts parse (and pass shellcheck, if it's installed)
#   3. Python tests: release tools, changelog, character library, no secrets
#   4. Swift unit tests (Tests/SpiderNotchTests.swift) compiled with the app code
#   5. The Windows app: its shared-logic tests, and that it compiles (needs .NET 10)
# ────────────────────────────────────────────────────────────────────
set -o pipefail
cd "$(dirname "$0")/.." || exit 1
FAILED=0
section() { printf "\n\033[1;35m==>\033[0m \033[1m%s\033[0m\n" "$1"; }
bad() { printf "\033[1;31m✗ %s\033[0m\n" "$1"; FAILED=1; }

section "Property lists and data files"
for f in SpiderNotch/Info.plist SpiderNotch/SpiderNotch.entitlements; do
  plutil -lint "$f" || bad "$f"
done
python3 -m json.tool SpiderNotch/Resources/Characters/Library.json >/dev/null && echo "Library.json: OK" || bad "Library.json"

section "Shell scripts"
for f in scripts/*.sh "Install SpiderNotch.command" "Make Release.command"; do
  bash -n "$f" || bad "$f doesn't parse"
done
if command -v shellcheck >/dev/null 2>&1; then
  shellcheck -S warning -x scripts/*.sh "Install SpiderNotch.command" "Make Release.command" || bad "shellcheck"
else
  echo "(shellcheck not installed; skipped)"
fi
echo "Scripts: OK"

section "Python tests"
python3 -m unittest discover -s Tests -p 'test_*.py' -v 2>&1 | tail -n 15 || bad "Python tests"

section "Swift unit tests"
SDK="$(xcrun --sdk macosx --show-sdk-path)"
mkdir -p build/tests
# Updater.swift builds without Sparkle here (#if canImport), so every app file is tested as is.
if xcrun swiftc -swift-version 5 -parse-as-library -suppress-warnings -D SPIDERNOTCH_TESTS \
     -module-name SpiderNotch -target "$(uname -m)-apple-macos14.0" -sdk "$SDK" \
     -o build/tests/SpiderNotchTests SpiderNotch/*.swift SpiderNotch/FanHelper/SMCFan.swift Tests/SpiderNotchTests.swift; then
  build/tests/SpiderNotchTests || bad "Swift unit tests"
else
  bad "Swift unit tests didn't compile"
fi

section "Fan helper compiles"
if xcrun swiftc -swift-version 5 -suppress-warnings -target "$(uname -m)-apple-macos14.0" -sdk "$SDK" \
     -o build/tests/SpiderNotchFanHelper SpiderNotch/FanHelper/*.swift SpiderNotch/FanProtocol.swift SpiderNotch/HardwareSensors.swift; then
  echo "Fan helper: OK"
else
  bad "Fan helper didn't compile"
fi
# Only the helper may write to the SMC: the app's own code must never send the write command.
if grep -n "writeBytes" SpiderNotch/*.swift; then
  bad "SMC write code found outside SpiderNotch/FanHelper"
fi

section "Windows app (shared logic tests, compiles)"
# Needs the .NET 10 SDK (on PATH, or in ~/.dotnet). Without it this is skipped:
# the Windows job in CI always runs it.
DOTNET=""
if command -v dotnet >/dev/null 2>&1; then
  DOTNET="$(command -v dotnet)"
elif [ -x "$HOME/.dotnet/dotnet" ]; then
  DOTNET="$HOME/.dotnet/dotnet"
fi
if [ -n "$DOTNET" ] && "$DOTNET" --list-sdks 2>/dev/null | grep -q '^10\.'; then
  export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
  "$DOTNET" run --project windows/tests/SpiderNotch.Core.Tests --configuration Release 2>&1 | tail -n 2 || bad "Windows core tests"
  if "$DOTNET" build windows/src/SpiderNotch.Windows --configuration Release --nologo --verbosity quiet > build/tests/windows-build.log 2>&1; then
    echo "Windows app: compiles"
  else
    grep -E "error" build/tests/windows-build.log | sort -u | head -n 20
    bad "Windows app didn't compile (build/tests/windows-build.log)"
  fi
else
  echo "(.NET 10 SDK not installed; skipped)"
fi

if [ "$FAILED" -ne 0 ]; then
  printf "\n\033[1;31mSome checks failed.\033[0m\n"
  exit 1
fi
printf "\n\033[1;32mAll checks passed.\033[0m\n"
