#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"

echo "==> Building MimuMonService"
swift build -c release --package-path "$ROOT/MimuMonService"

echo "==> Building MimuMonSettings"
swift build -c release --package-path "$ROOT/MimuMonSettings"

SVC="$ROOT/MimuMonService/.build/release/MimuMonService"
SET="$ROOT/MimuMonSettings/.build/release/MimuMonSettings"
echo "Service:  $SVC"
echo "Settings: $SET"
echo "Open Settings, point to the Service binary, then Install / Enable autostart."
