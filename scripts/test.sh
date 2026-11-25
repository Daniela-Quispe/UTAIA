#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet test backend/UTAIA.sln
(cd frontend && npm test)
(cd ai-service && .venv/bin/python -m pytest -q)
