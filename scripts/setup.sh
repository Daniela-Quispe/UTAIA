#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build backend/UTAIA.sln
(cd frontend && npm ci && npm run build)
(cd ai-service && python3 -m venv .venv && .venv/bin/python -m pip install -r requirements.txt)
