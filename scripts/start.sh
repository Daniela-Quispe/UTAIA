#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
project="$PWD"
mkdir -p .runtime
secret_file=.runtime/setup.env
if [ ! -f "$secret_file" ]; then
  (umask 077; python3 - <<'PY' > "$secret_file"
import secrets
for field in ("UTAIA_JWT_KEY", "UTAIA_AGENT_KEY", "UTAIA_ADMIN_PASSWORD", "UTAIA_DEMO_PASSWORD"):
    print(f"{field}={secrets.token_hex(32)}")
PY
)
fi
set -a
. "$secret_file"
set +a
export UTAIA_MODE=demo UTAIA_DATA_DIR="$project/.runtime/api-data" UTAIA_STATIC="$project/frontend/dist"
export UTAIA_MODEL="${UTAIA_MODEL:-qwen3:4b-instruct}"
(cd ai-service && exec .venv/bin/python -m uvicorn app.main:app --host 127.0.0.1 --port 8000 --no-access-log) &
assistant_pid=$!
trap 'kill "$assistant_pid" 2>/dev/null || true' EXIT
dotnet backend/UTAIA.Api/bin/Debug/net10.0/UTAIA.Api.dll --urls http://127.0.0.1:5187
